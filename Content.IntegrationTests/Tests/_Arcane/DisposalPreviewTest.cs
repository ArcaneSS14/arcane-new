using Content.IntegrationTests.Fixtures;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Disposal.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DisposalPreviewTest : GameTest
{
    [Test]
    public async Task DisposalUnitsShowAssembledOnlyInPreview()
    {
        var map = await Pair.CreateTestMap();
        var cases = new[] { ("DisposalUnit", "disposal", "condisposal"), ("MailingUnit", "mailing", "conmailing") };

        // A toilet shares DisposalUnitBase, but it does not opt in to the preview override.
        await Client.WaitAssertion(() =>
        {
            var toilet = CEntMan.Spawn("ToiletEmpty");
            try
            {
                AssertAnchorAppearance(CEntMan, toilet, false);
            }
            finally
            {
                CEntMan.DeleteEntity(toilet);
            }
        });

        foreach (var (prototype, assembled, unanchored) in cases)
        {
            await Client.WaitAssertion(() =>
            {
                var preview = CEntMan.Spawn(prototype);
                try
                {
                    var xform = CEntMan.GetComponent<TransformComponent>(preview);
                    Assert.That(xform.MapID, Is.EqualTo(MapId.Nullspace));
                    Assert.That(xform.ParentUid.IsValid(), Is.False);
                    Assert.That(xform.Anchored, Is.False);
                    AssertAnchorAppearance(CEntMan, preview, true);
                    AssertSprite(preview, assembled);

                    // A client-only entity entering the world must no longer use the preview state.
                    CEntMan.System<SharedTransformSystem>().SetCoordinates(preview, xform, map.CGridCoords);
                    Assert.That(xform.MapID, Is.Not.EqualTo(MapId.Nullspace));
                    Assert.That(xform.Anchored, Is.False);
                    AssertAnchorAppearance(CEntMan, preview, false);
                    AssertSprite(preview, unanchored);
                }
                finally
                {
                    CEntMan.DeleteEntity(preview);
                }
            });

            var unit = EntityUid.Invalid;
            await Server.WaitAssertion(() =>
            {
                unit = SEntMan.SpawnAtPosition(prototype, map.GridCoords);
                var xform = SEntMan.GetComponent<TransformComponent>(unit);
                Assert.That(xform.Anchored, Is.True);
                AssertAnchorAppearance(SEntMan, unit, true);
                SEntMan.System<SharedTransformSystem>().Unanchor(unit, xform);
                Assert.That(xform.Anchored, Is.False);
                AssertAnchorAppearance(SEntMan, unit, false);
            });

            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var uid = Pair.ToClientUid(unit);
                Assert.That(CEntMan.GetComponent<TransformComponent>(uid).Anchored, Is.False);
                AssertAnchorAppearance(CEntMan, uid, false);
                AssertSprite(uid, unanchored);
            });

            await Server.WaitAssertion(() =>
            {
                var transform = SEntMan.System<SharedTransformSystem>();
                Assert.That(transform.AnchorEntity(unit, SEntMan.GetComponent<TransformComponent>(unit)), Is.True);
                AssertAnchorAppearance(SEntMan, unit, true);
            });

            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var uid = Pair.ToClientUid(unit);
                Assert.That(CEntMan.GetComponent<TransformComponent>(uid).Anchored, Is.True);
                AssertAnchorAppearance(CEntMan, uid, true);
                AssertSprite(uid, assembled);
            });

            await Server.WaitPost(() => SEntMan.DeleteEntity(unit));
            await Pair.RunUntilSynced();
        }
    }

    private static void AssertAnchorAppearance(IEntityManager entities, EntityUid uid, bool expected)
    {
        var appearance = entities.System<SharedAppearanceSystem>();
        Assert.That(appearance.TryGetData<bool>(uid, AnchorVisuals.Anchored, out var anchored), Is.True);
        Assert.That(anchored, Is.EqualTo(expected));
    }

    private void AssertSprite(EntityUid uid, string expectedState)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        CEntMan.System<AppearanceSystem>().OnChangeData(uid, sprite);
        var sprites = CEntMan.System<SpriteSystem>();
        var layer = sprites.LayerMapGet((uid, sprite), DisposalUnitVisualLayers.Base);
        Assert.That(sprites.LayerGetRsiState((uid, sprite), layer).Name, Is.EqualTo(expectedState));
    }
}

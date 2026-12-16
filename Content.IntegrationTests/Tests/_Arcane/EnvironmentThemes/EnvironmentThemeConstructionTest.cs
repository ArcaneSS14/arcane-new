#nullable enable
using System.Linq;
using Content.Arcane.Client.EnvironmentThemes;
using Content.Client.Construction;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Construction.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Placement;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.EnvironmentThemes;

public sealed class EnvironmentThemeConstructionTest : InteractionTest
{
    [SidedDependency(Side.Client)] private EnvironmentThemeSystem _themes = default!;
    [SidedDependency(Side.Client)] private IPlacementManager _placement = default!;
    [SidedDependency(Side.Client)] private IResourceCache _resources = default!;

    private static readonly ProtoId<ConstructionPrototype> ReinforcedRecipe = "ReinforcedWall";
    private static readonly EntProtoId ReinforcedWall = "WallReinforced";
    private static readonly EntProtoId AirlockAssembly = "AirlockAssembly";

    [TestCase("WallReinforced")]
    [TestCase("WallReinforcedRust")]
    [TestCase("WallReinforcedChitin")]
    public async Task ReinforcedConstructionIconsAndTexturesUseRgeneric(string prototype)
    {
        await Client.WaitAssertion(() =>
        {
            _themes.ApplyTheme("OldArcane");
            var icon = new ResolvePrototypeIconEvent(CProtoMan.Index<EntityPrototype>(prototype));
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref icon);
            Assert.That(icon.Icon, Is.Not.Null);
            Assert.That(icon.Icon!.RsiState, Is.EqualTo("rgeneric"));
            var expected = _resources.GetResource<RSIResource>(SpriteSystem.TextureRoot / icon.Icon.RsiPath).RSI[icon.Icon.RsiState];
            var textures = new ResolvePrototypeTexturesEvent(icon.Prototype);
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref textures);
            Assert.That(textures.Textures, Has.Count.EqualTo(1));
            Assert.That(textures.Textures![0], Is.SameAs(expected), "Directional RSI state must survive the neutral texture hook.");
        });
    }

    [Test]
    public async Task RealConstructionGhostAndActiveCursorRefreshIdempotentlyOnThemeChanges()
    {
        await Client.WaitAssertion(() =>
        {
            var recipe = CProtoMan.Index(ReinforcedRecipe);
            var placement = (PlacementManager) _placement;
            _placement.BeginPlacing(new PlacementInformation { IsTile = false, PlacementOption = recipe.PlacementMode },
                new ConstructionPlacementHijack(recipe));
            _placement.Direction = Direction.East;
            Assert.That(CConSys.TrySpawnGhost(recipe, CEntMan.GetCoordinates(TargetCoords), Direction.South, out var ghost), Is.True);
            Assert.That(ghost, Is.Not.Null);
            var uid = ghost!.Value;
            var sprite = CComp<SpriteComponent>(uid);
            var component = CComp<ConstructionGhostComponent>(uid);
            Assert.That(component.TargetPrototype?.Id, Is.EqualTo("WallReinforced"));
            var count = sprite.AllLayers.Count();
            Assert.That(count, Is.EqualTo(1));

            for (var i = 0; i < 3; i++)
            {
                _themes.ApplyTheme("OldArcane");
                Assert.That(sprite.AllLayers.Single().RsiState.Name, Is.EqualTo("rgeneric"));
                var icon = new ResolvePrototypeIconEvent(CProtoMan.Index(ReinforcedWall));
                CEntMan.EventBus.RaiseEvent(EventSource.Local, ref icon);
                var expected = _resources.GetResource<RSIResource>(SpriteSystem.TextureRoot / icon.Icon!.RsiPath).RSI[icon.Icon.RsiState];
                Assert.That(placement.CurrentPlacementOverlayEntity, Is.Not.Null);
                var cursor = CComp<SpriteComponent>(placement.CurrentPlacementOverlayEntity!.Value);
                Assert.That(cursor.AllLayers.Count(), Is.EqualTo(1));
                Assert.That(cursor.AllLayers.Single().Rsi, Is.SameAs(expected.RSI));
                Assert.That(cursor.AllLayers.Single().RsiState, Is.EqualTo(expected.StateId));
                Assert.That(_placement.Direction, Is.EqualTo(Direction.East));
                Assert.That(CEntMan.HasComponent<EnvironmentThemeBaselineComponent>(uid), Is.False);
                Assert.That(CConSys.ApplyGhostVisuals((uid, component, sprite)), Is.True);
                Assert.That(sprite.AllLayers.Count(), Is.EqualTo(count));
                _themes.ApplyTheme("NewArcane");
                Assert.That(sprite.AllLayers.Single().RsiState.Name, Is.EqualTo("full"));
                Assert.That(sprite.AllLayers.Count(), Is.EqualTo(count));
            }
        });
    }

    [Test]
    public async Task SpriteOnlyConstructionGhostCopiesThemedDummyWithoutCapturingItAsNative()
    {
        await Client.WaitAssertion(() =>
        {
            var target = CProtoMan.Index(AirlockAssembly);
            Assert.That(target.TryComp(out IconComponent? _, CEntMan.ComponentFactory), Is.False);
            var uid = CSpawn("constructionghost");
            var ghost = CComp<ConstructionGhostComponent>(uid);
            var sprite = CComp<SpriteComponent>(uid);
            ghost.TargetPrototype = target.ID;
            _themes.ApplyTheme("OldArcane");
            Assert.That(CConSys.ApplyGhostVisuals((uid, ghost, sprite)), Is.True);
            var ev = new ConstructionGhostVisualsAppliedEvent(uid);
            CEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
            var themed = sprite.BaseRSI;
            Assert.That(themed, Is.Not.Null);
            Assert.That(themed!.Path.ToString(), Does.Contain("EnvironmentThemes/OldArcane/"));
            var count = sprite.AllLayers.Count();
            _themes.ApplyTheme("NewArcane");
            Assert.That(sprite.BaseRSI, Is.Not.SameAs(themed));
            Assert.That(sprite.BaseRSI!.Path.ToString(), Does.Not.Contain("EnvironmentThemes/"));
            Assert.That(CEntMan.HasComponent<EnvironmentThemeBaselineComponent>(uid), Is.False);
            _themes.ApplyTheme("OldArcane");
            Assert.That(sprite.BaseRSI, Is.SameAs(themed));
            Assert.That(sprite.AllLayers.Count(), Is.EqualTo(count));
        });
    }

    [TestCase("AirlockAssembly")]
    [TestCase("Girder")]
    public async Task SpriteOnlyConstructionCursorTexturesFollowActiveTheme(string prototype)
    {
        await Client.WaitAssertion(() =>
        {
            var proto = CProtoMan.Index<EntityPrototype>(prototype);
            Assert.That(proto.TryComp(out IconComponent? _, CEntMan.ComponentFactory), Is.False);

            _themes.ApplyTheme("OldArcane");
            var oldTextures = new ResolvePrototypeTexturesEvent(proto);
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref oldTextures);
            Assert.That(oldTextures.Textures, Is.Not.Null.And.Not.Empty);
            Assert.That(
                oldTextures.Textures!.OfType<RSI.State>().Any(state => state.RSI.Path.ToString().Contains("EnvironmentThemes/OldArcane/")),
                Is.True,
                $"Expected themed cursor texture for sprite-only prototype {prototype}.");

            _themes.ApplyTheme("NewArcane");
            var nativeTextures = new ResolvePrototypeTexturesEvent(proto);
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref nativeTextures);
            Assert.That(nativeTextures.Textures, Is.Null);
        });
    }

    protected override async Task TearDown()
    {
        await Client.WaitPost(() =>
        {
            _placement.Clear();
            CConSys.ClearAllGhosts();
            _themes.ApplyTheme("NewArcane");
        });
        await base.TearDown();
    }
}

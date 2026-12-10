using System.Collections.Generic;
using Content.Arcane.Common.Ghost;
using Content.Client.UserInterface.Systems.Ghost.Controls;
using Moq;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Tests.Client._Arcane.Ghost;

[TestFixture]
public sealed class GhostWarpPortraitCacheTest
{
    [TestCase("unchanged", true)]
    [TestCase("dead", false)]
    [TestCase("outfit", false)]
    [TestCase("body-sex", false)]
    [TestCase("marking-color", false)]
    [TestCase("removed", false)]
    public void ReconcileRetainsOnlyUnchangedPortraits(string change, bool retained)
    {
        var cache = new GhostWarpPortraitCache();
        var entity = new NetEntity(1);
        var texture = new Mock<IRenderTexture>();
        cache.Add(entity, texture.Object, MakePortrait(0, "Uniform", Color.Red), false);

        var unrelatedEntity = new NetEntity(2);
        var unrelatedTexture = new Mock<IRenderTexture>();
        cache.Add(unrelatedEntity, unrelatedTexture.Object, MakePortrait(0, "Uniform", Color.Red), false);

        var current = new Dictionary<NetEntity, (GhostWarpPortrait Portrait, bool Dead)>
        {
            [unrelatedEntity] = (MakePortrait(0, "Uniform", Color.Red), false),
        };
        if (change != "removed")
        {
            current[entity] = (MakePortrait(
                change == "body-sex" ? (byte) 1 : (byte) 0,
                change == "outfit" ? "Replacement" : "Uniform",
                change == "marking-color" ? Color.Blue : Color.Red), change == "dead");
        }

        cache.Reconcile(current);
        Assert.That(cache.TryGet(entity, out var cached), Is.EqualTo(retained));
        if (retained)
            Assert.That(cached, Is.SameAs(texture.Object));
        texture.Verify(value => value.Dispose(), retained ? Times.Never() : Times.Once());
        Assert.That(cache.TryGet(unrelatedEntity, out var unaffected), Is.True);
        Assert.That(unaffected, Is.SameAs(unrelatedTexture.Object));
        unrelatedTexture.Verify(value => value.Dispose(), Times.Never());
        cache.Clear();
    }

    private static GhostWarpPortrait MakePortrait(byte bodySex, string clothing, Color markingColor) =>
        new("MobHuman", new GhostWarpHumanoidPortrait("Human", bodySex, false, true,
            new List<GhostWarpOrganPortrait>
            {
                new("Torso", 0, Color.White, Color.Blue,
                    new List<GhostWarpMarkingPortrait> { new(0, "Marking", new List<Color> { markingColor }, false) },
                    null, null),
            },
            new Dictionary<string, string> { ["jumpsuit"] = clothing }));
}

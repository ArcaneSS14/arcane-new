using System;
using System.Numerics;
using Content.Arcane.Client.Photography;
using Content.Arcane.Shared.Photography;
using NUnit.Framework;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class SceneCaptureTest
{
    [Test]
    public void CropSamplesTheSceneAndBlacksOutPixelsBeyondTheViewport()
    {
        var side = ScenePhotoRules.Side;
        var pixelsPerTile = (float) side / ScenePhotoRules.WorldSide;
        var x = side / 4;
        var y = side / 5;
        using var scene = new Image<Rgba32>(side, side, new Rgba32(42, 75, 120));
        scene[x, y] = new Rgba32(240, 33, 2);

        var full = SceneCaptureSystem.Sample(scene, new Vector2(side / 2f, side / 2f), pixelsPerTile);
        var clipped = SceneCaptureSystem.Sample(scene, Vector2.Zero, pixelsPerTile);

        var index = (x + y * side) * 3;
        Assert.Multiple(() =>
        {
            Assert.That(ScenePhotoRules.ValidImage(full), Is.True);
            Assert.That(ScenePhotoRules.ValidImage(new byte[full.Length + 1]), Is.False);
            Assert.That(full[index], Is.EqualTo(240));
            Assert.That(full[index + 1], Is.EqualTo(33));
            Assert.That(full[index + 2], Is.EqualTo(2));
            Assert.That(clipped[0], Is.Zero);
            Assert.That(clipped[(side / 2 + side / 2 * side) * 3], Is.EqualTo(42));
        });
    }

    [Test]
    public void UploadRequiresAnExactSizedPacket()
    {
        const int expected = (ScenePhotoRules.PixelBytes + sizeof(uint)) * 8;
        Assert.Multiple(() =>
        {
            Assert.That(ScenePhotoUploadMessage.IsValidWireLength(expected), Is.True);
            Assert.That(ScenePhotoUploadMessage.IsValidWireLength(expected + 8), Is.False);
            Assert.That(ScenePhotoUploadMessage.IsValidWireLength(expected - 8), Is.False);
            Assert.That(ScenePhotoUploadMessage.IsValidWireLength(-1), Is.False);
        });
    }

    [Test]
    public void HandlingLogKeepsTheOriginalShotReference()
    {
        var id = Guid.NewGuid();
        var pick = $"Picked up photograph [photo 50:{id:N}]";
        var drop = $"Dropped photograph [photo 50:{id:N}]";

        Assert.That(ScenePhotoAuditReference.TryFind(pick, out var round, out var parsed), Is.True);
        Assert.That(round, Is.EqualTo(50));
        Assert.That(parsed, Is.EqualTo(id));
        Assert.That(ScenePhotoAuditReference.TryFind(drop, out _, out parsed), Is.True);
        Assert.That(parsed, Is.EqualTo(id));
        Assert.That(ScenePhotoAuditReference.TryFind(drop + "x", out _, out _), Is.False);
        Assert.That(ScenePhotoAuditReference.TryFind("picked up a normal photograph", out _, out _), Is.False);
    }
}

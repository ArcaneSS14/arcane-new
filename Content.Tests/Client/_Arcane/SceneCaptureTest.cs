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
        using var scene = new Image<Rgba32>(96, 96, new Rgba32(42, 75, 120));
        scene[13, 9] = new Rgba32(240, 33, 2);

        var full = SceneCaptureSystem.Sample(scene, new Vector2(48, 48), 32);
        var clipped = SceneCaptureSystem.Sample(scene, Vector2.Zero, 32);

        var index = (13 + 9 * 96) * 3;
        Assert.Multiple(() =>
        {
            Assert.That(ScenePhotoRules.ValidImage(full), Is.True);
            Assert.That(ScenePhotoRules.ValidImage(new byte[full.Length + 1]), Is.False);
            Assert.That(full[index], Is.EqualTo(240));
            Assert.That(full[index + 1], Is.EqualTo(33));
            Assert.That(full[index + 2], Is.EqualTo(2));
            Assert.That(clipped[0], Is.Zero);
            Assert.That(clipped[(48 + 48 * 96) * 3], Is.EqualTo(42));
        });
    }
}

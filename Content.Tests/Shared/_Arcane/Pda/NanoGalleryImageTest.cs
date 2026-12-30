using System;
using Content.Arcane.Shared.NanoGallery;
using Content.Arcane.Shared.Paint;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Shared._Arcane.Pda;

[TestFixture]
public sealed class NanoGalleryImageTest
{
    [Test]
    public void CaptureResizesAndCopiesTheSource()
    {
        var width = Math.Min(PaintImage.MaxDimension, PdaMediaImage.MaxSide * 4);
        var height = width / 8;
        var source = new PaintImage(width, height, Color.Red);
        var capture = PdaMediaImage.FromPaint(source)!;
        Assert.That(capture.Width, Is.EqualTo(Math.Min(width, PdaMediaImage.MaxSide)));
        Assert.That(capture.Height, Is.EqualTo(Math.Max(1, height * capture.Width / width)));
        source.Palette[0] = Color.Blue;
        Assert.That(capture.Palette![0], Is.EqualTo(Color.Red));
        Assert.That(capture.IsValid(), Is.True);
        Assert.That((capture with { Palette = null }).IsValid(), Is.False);
    }
}

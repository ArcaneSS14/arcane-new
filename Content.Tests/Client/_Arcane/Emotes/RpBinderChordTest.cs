using Content.Arcane.Client.Chat.RpBinder;
using NUnit.Framework;
using Robust.Client.Input;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderChordTest
{
    [TestCase(Keyboard.Key.W, Keyboard.Key.Unknown, Keyboard.Key.Unknown, true)]
    [TestCase(Keyboard.Key.W, Keyboard.Key.Shift, Keyboard.Key.Control, true)]
    [TestCase(Keyboard.Key.Shift, Keyboard.Key.W, Keyboard.Key.Unknown, true)]
    [TestCase(Keyboard.Key.W, Keyboard.Key.Control, Keyboard.Key.Unknown, false)]
    [TestCase(Keyboard.Key.E, Keyboard.Key.Shift, Keyboard.Key.Unknown, false)]
    public void DetectsNestedNativeChordsWithoutRejectingPartialOverlap(
        Keyboard.Key key, Keyboard.Key mod1, Keyboard.Key mod2, bool overlaps)
    {
        var chord = new RpChord { Key = Keyboard.Key.W, Shift = true };
        Assert.That(chord.Overlaps(key, mod1, mod2, Keyboard.Key.Unknown), Is.EqualTo(overlaps));
    }

    [Test]
    public void DetectsNestedBinderChordsInEitherOrder()
    {
        var shortChord = new RpChord { Key = Keyboard.Key.F8 };
        var longChord = new RpChord { Key = Keyboard.Key.F8, Ctrl = true };
        Assert.That(shortChord.Overlaps(longChord), Is.True);
        Assert.That(longChord.Overlaps(shortChord), Is.True);
    }
}

using Content.Client.Options.UI.Tabs;
using NUnit.Framework;
using Robust.Client.Input;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class KeyChordTest
{
    [Test]
    public void SameKeysConflictRegardlessOfReleasedKey()
    {
        const Keyboard.Key empty = Keyboard.Key.Unknown;
        var controlFirst = new KeyRebindTab.KeyChord(Keyboard.Key.Control, Keyboard.Key.Shift, empty, empty);
        var shiftFirst = new KeyRebindTab.KeyChord(Keyboard.Key.Shift, Keyboard.Key.Control, empty, empty);
        var otherChord = new KeyRebindTab.KeyChord(Keyboard.Key.Control, Keyboard.Key.Alt, empty, empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(controlFirst, Is.EqualTo(shiftFirst));
            Assert.That(controlFirst.GetHashCode(), Is.EqualTo(shiftFirst.GetHashCode()));
            Assert.That(controlFirst, Is.Not.EqualTo(otherChord));
        }
    }

    [Test]
    public void AllFourKeySlotsAffectTheChord()
    {
        var first = new KeyRebindTab.KeyChord(Keyboard.Key.Control, Keyboard.Key.Shift, Keyboard.Key.Alt, Keyboard.Key.A);
        var equivalent = new KeyRebindTab.KeyChord(Keyboard.Key.A, Keyboard.Key.Alt, Keyboard.Key.Control, Keyboard.Key.Shift);
        var missingKey = new KeyRebindTab.KeyChord(Keyboard.Key.A, Keyboard.Key.Alt, Keyboard.Key.Control, Keyboard.Key.Unknown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(equivalent));
            Assert.That(first, Is.Not.EqualTo(missingKey));
        }
    }
}

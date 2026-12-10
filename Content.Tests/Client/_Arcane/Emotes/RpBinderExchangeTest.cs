using System.Text;
using Content.Client._Arcane.Emotes;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderExchangeTest
{
    [Test]
    public void ImportRejectsExcessiveDeclaredCounts()
        => Assert.That(RpBinderExchange.Parse(Encoding.UTF8.GetBytes("SS14-RPB\t1\nS\t0\t1\t999999\t1\n")), Is.Null);
}

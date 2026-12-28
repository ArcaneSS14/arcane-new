using Content.Goobstation.Shared.Weapons.DelayedKnockdown;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Inventory;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DelayedKnockdownArmorRelayTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task WornProtectionChangesDelayedKnockdownTimings()
    {
        await Server.WaitAssertion(() =>
        {
            var armor = SEntMan.SpawnAttachedTo("ClothingOuterVestWeb", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, armor, "outerClothing", force: true), Is.True);

            var protection = SEntMan.GetComponent<ModifyDelayedKnockdownComponent>(armor);
            // Set known modifiers independent of armor balance changes.
            protection.DelayDelta = TimeSpan.FromSeconds(3);
            protection.KnockdownTimeDelta = TimeSpan.FromSeconds(-3);

            var system = SEntMan.System<DelayedKnockdownOnHitSystem>();
            var delay = TimeSpan.FromSeconds(2);
            var duration = TimeSpan.FromSeconds(4);
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 1,
                out var modifiedDelay, out var modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(modifiedDuration, Is.EqualTo(TimeSpan.FromSeconds(1)));

            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f,
                out modifiedDelay, out modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(TimeSpan.FromSeconds(3.5)));
            Assert.That(modifiedDuration, Is.EqualTo(TimeSpan.FromSeconds(1)));

            protection.Cancel = true;
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 1, out _, out _), Is.False);
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f, out _, out _), Is.False);
        });
    }
}

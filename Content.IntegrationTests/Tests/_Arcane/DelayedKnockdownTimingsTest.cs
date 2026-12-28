using Content.Goobstation.Common.Weapons.DelayedKnockdown;
using Content.Goobstation.Shared.Weapons.DelayedKnockdown;
using Content.IntegrationTests.Tests.Interaction;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DelayedKnockdownTimingsTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task TimingsRespectProtectionWithoutChangingPendingKnockdown()
    {
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<DelayedKnockdownOnHitSystem>();
            var delay = TimeSpan.FromSeconds(2);
            var duration = TimeSpan.FromSeconds(4);

            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f,
                out var modifiedDelay, out var modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(delay));
            Assert.That(modifiedDuration, Is.EqualTo(duration));
            Assert.That(SEntMan.HasComponent<DelayedKnockdownComponent>(SPlayer), Is.False);

            var protection = SEntMan.AddComponent<ModifyDelayedKnockdownComponent>(SPlayer);
            protection.DelayDelta = TimeSpan.FromSeconds(3);
            protection.KnockdownTimeDelta = TimeSpan.FromSeconds(-3);

            // The ordinary direct hit still uses the full modifier.
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 1,
                out modifiedDelay, out modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(modifiedDuration, Is.EqualTo(TimeSpan.FromSeconds(1)));

            var pending = SEntMan.AddComponent<DelayedKnockdownComponent>(SPlayer);
            pending.Started = Server.Timing.CurTime;
            pending.Delay = TimeSpan.FromSeconds(10);
            pending.NextKnockdown = pending.Started + pending.Delay;
            pending.KnockdownTime = TimeSpan.FromSeconds(6);
            var start = pending.Started;
            var next = pending.NextKnockdown;

            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f,
                out modifiedDelay, out modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(TimeSpan.FromSeconds(3.5)));
            Assert.That(modifiedDuration, Is.EqualTo(TimeSpan.FromSeconds(1)));

            protection.Cancel = true;
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f, out _, out _), Is.False);

            protection.Cancel = false;
            protection.DelayDelta = TimeSpan.MaxValue;
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f, out _, out _), Is.False);

            // A negative modifier must not turn a sentinel into a very long finite duration.
            protection.DelayDelta = TimeSpan.FromSeconds(-3);
            Assert.That(system.TryGetKnockdownTimings(SPlayer, TimeSpan.MaxValue, duration, 0.5f, out _, out _), Is.False);
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, TimeSpan.MaxValue, 0.5f, out _, out _), Is.False);

            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f,
                out modifiedDelay, out modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(TimeSpan.FromSeconds(0.5)));
            Assert.That(modifiedDuration, Is.EqualTo(TimeSpan.FromSeconds(1)));

            protection.DelayDelta = TimeSpan.FromSeconds(-4);
            protection.KnockdownTimeDelta = TimeSpan.FromSeconds(-5);
            Assert.That(system.TryGetKnockdownTimings(SPlayer, delay, duration, 0.5f,
                out modifiedDelay, out modifiedDuration), Is.True);
            Assert.That(modifiedDelay, Is.EqualTo(TimeSpan.Zero));
            Assert.That(modifiedDuration, Is.EqualTo(TimeSpan.Zero));

            Assert.That(SEntMan.GetComponent<DelayedKnockdownComponent>(SPlayer), Is.SameAs(pending));
            Assert.That(pending.Started, Is.EqualTo(start));
            Assert.That(pending.NextKnockdown, Is.EqualTo(next));
            Assert.That(pending.Delay, Is.EqualTo(TimeSpan.FromSeconds(10)));
            Assert.That(pending.KnockdownTime, Is.EqualTo(TimeSpan.FromSeconds(6)));
            SEntMan.RemoveComponent<DelayedKnockdownComponent>(SPlayer);
        });
    }
}

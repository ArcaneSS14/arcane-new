using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.PainFlash;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;
using ClientPainFlashSystem = Content.Arcane.Client.PainFlash.PainFlashSystem;
using PainFlashOverlay = Content.Arcane.Client.PainFlash.PainFlashOverlay;

namespace Content.IntegrationTests.Tests._Arcane.PainFlash;

[TestOf(typeof(ClientPainFlashSystem))]
public sealed class PainFlashTest : GameTest
{
    private static readonly FixedPoint2 ExpectedPain = 20;

    [SidedDependency(Side.Server)] private readonly PainFlashTestSystem _serverMessages = null!;
    [SidedDependency(Side.Client)] private readonly IOverlayManager _overlays = null!;
    [SidedDependency(Side.Client)] private readonly IPlayerManager _player = null!;

    [Test]
    public async Task VoxInheritsPainFlashWithoutPerishable()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SSpawn("MobHuman");
            var vox = SSpawn("MobVox");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SHasComp<PainFlashComponent>(human), Is.True);
                Assert.That(SHasComp<PerishableComponent>(human), Is.True);
                Assert.That(SHasComp<PainFlashComponent>(vox), Is.True);
                Assert.That(SHasComp<PerishableComponent>(vox), Is.False);
            }
        });
    }

    [Test]
    public async Task ConfirmationOnALaterTickProducesOneFlash()
    {
        await ConfigurePainFlash();
        var (body, _, bodyNet, _) = await SpawnBodies();

        try
        {
            await Pair.SyncTicks(0);
            GameTick predictionTick = default;
            await Client.WaitAssertion(() =>
            {
                predictionTick = CGameTiming.CurTick;
                RaiseDamage(CEntMan, CEntMan.GetEntity(bodyNet));
                Assert.That(GetOverlay().CurrentPain, Is.Zero);
            });

            await RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SGameTiming.CurTick, Is.GreaterThan(predictionTick));
                RaiseDamage(SEntMan, body);
            });

            await Pair.ReallyBeIdle(5);
            await Client.WaitAssertion(() =>
                Assert.That(GetOverlay().CurrentPain, Is.GreaterThan(0f).And.LessThanOrEqualTo(ExpectedPain.Float())));
        }
        finally
        {
            await DetachPlayer();
        }
    }

    [Test]
    public async Task DistinctEqualHitsInOneTickBothProduceFlashes()
    {
        await ConfigurePainFlash();
        var (body, _, _, _) = await SpawnBodies();

        try
        {
            await Server.WaitPost(() =>
            {
                RaiseDamage(SEntMan, body);
                RaiseDamage(SEntMan, body);
            });

            await Pair.ReallyBeIdle(5);
            await Client.WaitAssertion(() =>
                Assert.That(GetOverlay().CurrentPain, Is.GreaterThan(ExpectedPain.Float())
                    .And.LessThanOrEqualTo(2 * ExpectedPain.Float())));
        }
        finally
        {
            await DetachPlayer();
        }
    }

    [Test]
    public async Task DelayedOldBodyConfirmationDoesNotAffectCurrentBody()
    {
        await ConfigurePainFlash();
        var (_, currentBody, oldBodyNet, currentBodyNet) = await SpawnBodies();

        try
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, currentBody));
            await RunTicksSync(5);
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.GetNetEntity(_player.LocalEntity), Is.EqualTo(currentBodyNet)));

            await Server.WaitPost(() => _serverMessages.Send(
                new PainFlashMessage(oldBodyNet, ExpectedPain), ServerSession!));
            await Pair.ReallyBeIdle(5);
            await Client.WaitAssertion(() => Assert.That(GetOverlay().CurrentPain, Is.Zero));

            await Server.WaitPost(() => RaiseDamage(SEntMan, currentBody));
            await Pair.ReallyBeIdle(5);
            await Client.WaitAssertion(() =>
                Assert.That(GetOverlay().CurrentPain, Is.GreaterThan(0f).And.LessThanOrEqualTo(ExpectedPain.Float())));
        }
        finally
        {
            await DetachPlayer();
        }
    }

    private async Task<(EntityUid OldBody, EntityUid CurrentBody, NetEntity OldBodyNet, NetEntity CurrentBodyNet)> SpawnBodies()
    {
        await Pair.CreateTestMap();

        EntityUid oldBody = default;
        EntityUid currentBody = default;
        NetEntity oldBodyNet = default;
        NetEntity currentBodyNet = default;
        await Server.WaitPost(() =>
        {
            oldBody = SSpawnAtPosition("MobHuman", TestMap!.GridCoords);
            currentBody = SSpawnAtPosition("MobVox", TestMap.GridCoords);

            // Keep ambient damage from generating unrelated pain messages during the test.
            // RaiseDamage injects a DamageChangedEvent directly, so the scripted hits still work.
            var godmode = SEntMan.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(oldBody);
            godmode.EnableGodmode(currentBody);

            oldBodyNet = SEntMan.GetNetEntity(oldBody);
            currentBodyNet = SEntMan.GetNetEntity(currentBody);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, oldBody);
        });

        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetNetEntity(_player.LocalEntity), Is.EqualTo(oldBodyNet)));

        return (oldBody, currentBody, oldBodyNet, currentBodyNet);
    }

    private async Task DetachPlayer()
    {
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null));
        await RunTicksSync(2);
    }

    private async Task ConfigurePainFlash()
    {
        await OverrideCVar(Side.Client, ArcaneCVars.PainFlashEnabled, true);
        await OverrideCVar(Side.Client, ArcaneCVars.PainFlashIntensity, 1f);
    }

    private static void RaiseDamage(IEntityManager entityManager, EntityUid body)
    {
        var damage = new DamageSpecifier
        {
            DamageDict =
            {
                ["Blunt"] = ExpectedPain,
                ["Heat"] = -5,
            },
        };
        var message = new DamageChangedEvent(
            entityManager.GetComponent<DamageableComponent>(body),
            damage,
            interruptsDoAfters: false,
            origin: null);
        entityManager.EventBus.RaiseLocalEvent(body, message);
    }

    private PainFlashOverlay GetOverlay()
    {
        Assert.That(_overlays.TryGetOverlay<PainFlashOverlay>(out var overlay), Is.True);
        return overlay!;
    }
}

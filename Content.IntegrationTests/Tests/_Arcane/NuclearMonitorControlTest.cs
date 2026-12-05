using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Coordinates;
using Content.Shared.DeviceLinking;
using Content.Shared.Lock;
using Content.Shared.Power.EntitySystems;
using Content.Trauma.Shared.Nuclear.Monitor;
using Content.Trauma.Shared.Nuclear.Reactor;
using Content.Trauma.Shared.Nuclear.Turbine;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed partial class NuclearMonitorControlTest : InteractionTest
{
    private static readonly EntProtoId Apc = "DebugAPCRecharging";
    private static readonly new EntProtoId Cable = "CableApcExtension";
    private static readonly EntProtoId ReactorProto = "NuclearReactorCrew";
    private static readonly EntProtoId ReactorMonitorProto = "NuclearReactorMonitor";
    private static readonly EntProtoId TurbineProto = "Turbine";
    private static readonly EntProtoId TurbineMonitorProto = "GasTurbineMonitor";
    private const string ReactorSourcePort = "NuclearReactorDataSender";
    private const string ReactorSinkPort = "NuclearReactorDataReceiver";
    private static readonly float[] InfiniteValues = [float.PositiveInfinity, float.NegativeInfinity];

    [SidedDependency(Side.Server)] private SharedDeviceLinkSystem _deviceLink = default!;
    [SidedDependency(Side.Server)] private LockSystem _lock = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private SharedPowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _ui = default!;
    [SidedDependency(Side.Server)] private NuclearReactorSystem _reactors = default!;
    [SidedDependency(Side.Server)] private TurbineSystem _turbines = default!;

    [Test]
    public async Task ReactorMonitorControlsReactorAndReceivesUiState()
    {
        var reactor = EntityUid.Invalid;
        var monitor = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            var grid = MapData.Grid;
            var gridUid = grid.Owner;
            var tile = new Tile(1);
            for (var x = -4; x <= 6; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    _map.SetTile(grid, new Vector2i(x, y), tile);
                }
            }

            SEntMan.SpawnAttachedTo(Apc, MapData.GridCoords);
            SEntMan.SpawnAttachedTo(Cable, MapData.GridCoords);
            reactor = SEntMan.SpawnAttachedTo(ReactorProto, gridUid.ToCoordinates(4, 0));
            monitor = SEntMan.SpawnAttachedTo(ReactorMonitorProto, gridUid.ToCoordinates(0, -1));
            _deviceLink.ToggleLink(null, reactor, monitor, ReactorSourcePort, ReactorSinkPort);
        });

        var netMonitor = SEntMan.GetNetEntity(monitor);
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_power.IsPowered(monitor), Is.True);
            Assert.That(SComp<NuclearMonitorComponent>(monitor).Linked, Is.EqualTo(reactor));
            Assert.That(_lock.IsLocked(monitor), Is.True);
            Assert.That(_lock.IsLocked(reactor), Is.True);
        });

        await Activate(netMonitor);
        await RunTicksSync(10);

        // Locked monitor must reject control rod adjustments.
        var initialInsertion = SComp<NuclearReactorComponent>(reactor).ControlRodInsertion;
        await SendBui(NuclearReactorUiKey.Key, new ReactorAdjustControlRodsMessage(-0.5f), netMonitor);
        await RunTicksSync(5);
        Assert.That(SComp<NuclearReactorComponent>(reactor).ControlRodInsertion, Is.EqualTo(initialInsertion));

        // Unlocking only the monitor (leaving the reactor locked) allows adjusting control rods.
        await Server.WaitPost(() => _lock.Unlock(monitor, SPlayer));
        await RunTicksSync(5);
        await SendBui(NuclearReactorUiKey.Key, new ReactorAdjustControlRodsMessage(-0.5f), netMonitor);
        await RunTicksSync(5);
        Assert.That(SComp<NuclearReactorComponent>(reactor).ControlRodInsertion, Is.EqualTo(initialInsertion - 0.5f).Within(0.001f));

        foreach (var value in InfiniteValues)
        {
            await SendBui(NuclearReactorUiKey.Key, new ReactorAdjustControlRodsMessage(value), netMonitor);
            Assert.That(SComp<NuclearReactorComponent>(reactor).ControlRodInsertion,
                Is.EqualTo(initialInsertion - 0.5f).Within(0.001f));
        }

        // The network serializer normalizes NaN to zero. Check the setter through a local call.
        await Server.WaitAssertion(() =>
        {
            var reactorComp = SComp<NuclearReactorComponent>(reactor);
            Assert.That(_reactors.AdjustControlRods((reactor, reactorComp), float.NaN), Is.False);
            Assert.That(reactorComp.ControlRodInsertion, Is.EqualTo(initialInsertion - 0.5f).Within(0.001f));
        });

        // Monitor update loop delivers slot UI state to the monitor itself and schedules NextUpdate.
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ui.TryGetUiState<NuclearReactorBuiState>(monitor, NuclearReactorUiKey.Key, out var state), Is.True);
            Assert.That(state!.SlotData.Length, Is.EqualTo(SComp<NuclearReactorComponent>(reactor).GridSize));
            Assert.That(SComp<NuclearReactorMonitorComponent>(monitor).NextUpdate, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(_ui.IsUiOpen(reactor, NuclearReactorUiKey.Key), Is.False);
            Assert.That(_ui.IsUiOpen(monitor, NuclearReactorUiKey.Key), Is.True);
        });

        var replacement = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            replacement = SEntMan.SpawnAttachedTo(ReactorProto, MapData.Grid.Owner.ToCoordinates(-3, 1));
            _deviceLink.ToggleLink(null, replacement, monitor, ReactorSourcePort, ReactorSinkPort);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<NuclearMonitorComponent>(monitor).Linked, Is.EqualTo(replacement));
            Assert.That(_ui.IsUiOpen(monitor, NuclearReactorUiKey.Key), Is.False);
            Assert.That(_ui.TryGetUiState<NuclearReactorBuiState>(monitor, NuclearReactorUiKey.Key, out _), Is.False);
        });

        await RunTicksSync(10);
        await Activate(netMonitor);
        await RunTicksSync(10);

        // Removing the old device link leaves the current session and target intact.
        await Server.WaitPost(() => _deviceLink.ToggleLink(null, reactor, monitor, ReactorSourcePort, ReactorSinkPort));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<NuclearMonitorComponent>(monitor).Linked, Is.EqualTo(replacement));
            Assert.That(_ui.IsUiOpen(monitor, NuclearReactorUiKey.Key), Is.True);
        });

        var replacementInsertion = SComp<NuclearReactorComponent>(replacement).ControlRodInsertion;
        await SendBui(NuclearReactorUiKey.Key, new ReactorAdjustControlRodsMessage(-0.5f), netMonitor);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<NuclearReactorComponent>(replacement).ControlRodInsertion,
                Is.EqualTo(replacementInsertion - 0.5f).Within(0.001f));
            Assert.That(SComp<NuclearReactorComponent>(reactor).ControlRodInsertion,
                Is.EqualTo(initialInsertion - 0.5f).Within(0.001f));
        });

        await Server.WaitPost(() => _deviceLink.ToggleLink(null, replacement, monitor, ReactorSourcePort, ReactorSinkPort));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<NuclearMonitorComponent>(monitor).Linked, Is.Null);
            Assert.That(_ui.IsUiOpen(monitor, NuclearReactorUiKey.Key), Is.False);
        });
    }

    [Test]
    public async Task TurbineMonitorControlsLinkedTurbine()
    {
        var turbine = EntityUid.Invalid;
        var monitor = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            var grid = MapData.Grid;
            var gridUid = grid.Owner;
            var tile = new Tile(1);
            for (var x = -3; x <= 6; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    _map.SetTile(grid, new Vector2i(x, y), tile);
                }
            }

            SEntMan.SpawnAttachedTo(Apc, MapData.GridCoords);
            SEntMan.SpawnAttachedTo(Cable, MapData.GridCoords);
            turbine = SEntMan.SpawnAttachedTo(TurbineProto, gridUid.ToCoordinates(4, 0));
            monitor = SEntMan.SpawnAttachedTo(TurbineMonitorProto, gridUid.ToCoordinates(0, -1));
            _deviceLink.ToggleLink(null, turbine, monitor, "GasTurbineDataSender", "GasTurbineDataReceiver");
        });

        var netMonitor = SEntMan.GetNetEntity(monitor);
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_power.IsPowered(monitor), Is.True);
            Assert.That(SComp<NuclearMonitorComponent>(monitor).Linked, Is.EqualTo(turbine));
        });

        await Activate(netMonitor);
        await RunTicksSync(10);

        await Server.WaitPost(() => _lock.Unlock(monitor, SPlayer));
        await RunTicksSync(5);

        await SendBui(TurbineUiKey.Key, new TurbineChangeFlowRateMessage(500f), netMonitor);
        await SendBui(TurbineUiKey.Key, new TurbineChangeStatorLoadMessage(1500f), netMonitor);
        await RunTicksSync(5);

        foreach (var value in InfiniteValues)
        {
            await SendBui(TurbineUiKey.Key, new TurbineChangeFlowRateMessage(value), netMonitor);
            await SendBui(TurbineUiKey.Key, new TurbineChangeStatorLoadMessage(value), netMonitor);
        }

        await Server.WaitAssertion(() =>
        {
            var turbineComp = SComp<TurbineComponent>(turbine);
            Assert.That(_turbines.SetFlowRate((turbine, turbineComp), float.NaN), Is.False);
            Assert.That(_turbines.SetStatorLoad((turbine, turbineComp), float.NaN), Is.False);
            Assert.That(turbineComp.FlowRate, Is.EqualTo(500f).Within(0.001f));
            Assert.That(turbineComp.StatorLoad, Is.EqualTo(1500f).Within(0.001f));
        });
    }
}

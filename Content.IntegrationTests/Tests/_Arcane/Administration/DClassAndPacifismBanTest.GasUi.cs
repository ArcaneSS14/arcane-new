#nullable enable
using System.Linq;
using Content.Client.Atmos.UI;
using Content.Client.UserInterface.Systems.Atmos.GasTank;
using Content.Shared._Arcane.Administration;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Database;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using GasCanisterComponent = Content.Shared.Atmos.Piping.Unary.Components.GasCanisterComponent;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task HardRestrictionsResetCanisterAndTankControlsWithoutChangingGasState()
    {
        await CreateBan(BanType.HardPacifism);
        EntityUid canister = default;
        EntityUid tank = default;
        NetEntity netCanister = default;
        NetEntity netTank = default;
        var canisterPressure = 0f;
        var tankPressure = 0f;
        await Server.WaitPost(() =>
        {
            canister = SpawnOnMap("StorageCanister");
            var canisterComp = SComp<GasCanisterComponent>(canister);
            canisterComp.Air.SetMoles(Gas.Plasma, 10);
            canisterPressure = canisterComp.ReleasePressure;
            SEntMan.Dirty(canister, canisterComp);
            tank = SpawnOnMap("OxygenTankFilled");
            tankPressure = SComp<GasTankComponent>(tank).ReleasePressure;
            netCanister = SEntMan.GetNetEntity(canister);
            netTank = SEntMan.GetNetEntity(tank);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(canister, GasCanisterUiKey.Key, _body), Is.True);
            Assert.That(ui.TryOpenUi(tank, SharedGasTankUiKey.Key, _body), Is.True);
        });
        try
        {
            // Opening the safe tank first models an already-open UI when its contents become restricted.
            await Server.WaitPost(() =>
            {
                var tankComp = SComp<GasTankComponent>(tank);
                tankComp.Air.SetMoles(Gas.Tritium, 1);
                SEntMan.Dirty(tank, tankComp);
            });
            await Pair.RunUntilSynced();
            GasCanisterWindow window = null!;
            await Client.WaitAssertion(() =>
            {
                window = Client.Resolve<IUserInterfaceManager>().WindowRoot.Children.OfType<GasCanisterWindow>().Single();
                Assert.That(CEntMan.GetComponent<PunishmentRestrictionComponent>(Client.Session!.AttachedEntity!.Value).HardRestricted, Is.True);
            });
            await ClickPanelControl(window.FindControl<Button>("ReleaseValveOpenButton"));
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                Assert.That(window.FindControl<Button>("ReleaseValveOpenButton").Pressed, Is.False);
                Assert.That(window.FindControl<Button>("ReleaseValveCloseButton").Pressed, Is.True);
                var localCanister = CEntMan.GetEntity(netCanister);
                var component = CEntMan.GetComponent<GasCanisterComponent>(localCanister);
                var spin = window.FindControl<FloatSpinBox>("ReleasePressure");
                var slider = window.FindControl<Slider>("ReleasePressureSlider");
                var actor = Client.Session!.AttachedEntity!.Value;
                var pressureEvents = 0;
                window.ReleasePressureSet += _ => pressureEvents++;
                foreach (var changeSpin in new[] { false, true })
                {
                    spin.Value = component.ReleasePressure + (changeSpin ? 10 : 0);
                    slider.SetValueWithoutEvent(component.ReleasePressure + 10);
                    CEntMan.EventBus.RaiseLocalEvent(localCanister,
                        new GasCanisterChangeReleasePressureMessage(component.ReleasePressure + 10) { Actor = actor });
                    Assert.That(spin.Value, Is.EqualTo(component.ReleasePressure));
                    Assert.That(slider.Value, Is.EqualTo(component.ReleasePressure));
                }
                Assert.That(pressureEvents, Is.Zero, "Resetting controls must not send another pressure request.");

                var tankWindow = Client.Resolve<IUserInterfaceManager>().WindowRoot.Children.OfType<GasTankWindow>().Single();
                var tankSpin = GasUiDescendants(tankWindow).OfType<FloatSpinBox>().Single();
                var tankPressureEvents = 0;
                tankWindow.OnOutputPressure += _ => tankPressureEvents++;
                GasUiDescendants(tankSpin).OfType<LineEdit>().Single().GrabKeyboardFocus();
                Assert.That(tankSpin.HasKeyboardFocus(), Is.True);
                var localTank = CEntMan.GetEntity(netTank);
                var tankComp = CEntMan.GetComponent<GasTankComponent>(localTank);
                tankSpin.Value = tankComp.ReleasePressure + 10;
                CEntMan.EventBus.RaiseLocalEvent(localTank,
                    new GasTankSetPressureMessage { Actor = actor, Pressure = tankSpin.Value });
                Assert.That(tankSpin.Value, Is.EqualTo(tankComp.ReleasePressure));
                Assert.That(tankPressureEvents, Is.Zero, "A focused pressure reset must not recurse through OnValueChanged.");
                CEntMan.EventBus.RaiseLocalEvent(localTank, new GasTankToggleInternalsMessage { Actor = actor });
                Assert.That(tankComp.IsConnected, Is.False);
            });
            await Server.WaitAssertion(() =>
            {
                var component = SComp<GasCanisterComponent>(canister);
                Assert.That(component.ReleaseValveOpen, Is.False);
                Assert.That(component.ReleasePressure, Is.EqualTo(canisterPressure));
                Assert.That(SComp<GasTankComponent>(tank).ReleasePressure, Is.EqualTo(tankPressure));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                var ui = SEntMan.System<SharedUserInterfaceSystem>();
                ui.CloseUi(canister, GasCanisterUiKey.Key, _body);
                ui.CloseUi(tank, SharedGasTankUiKey.Key, _body);
            });
            await Pair.RunUntilSynced();
        }
    }

    private static IEnumerable<Control> GasUiDescendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in GasUiDescendants(child))
                yield return descendant;
        }
    }
}

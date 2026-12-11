using Content.Shared.Containers.ItemSlots;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using JetBrains.Annotations;

namespace Content.Arcane.Client.Kitchen.UI;

/// <summary>
/// Connects the grinder's existing predicted messages to the Arcane window.
/// </summary>
[UsedImplicitly]
public sealed class ArcaneGrinderBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private ArcaneGrinderWindow? _menu;

    protected override void Open()
    {
        // Predicted opening may be replayed while the window is still active.
        if (_menu is { IsOpen: true })
            return;

        base.Open();

        _menu = this.CreateWindow<ArcaneGrinderWindow>();
        _menu.SetEntity(Owner);
        _menu.OnToggleAuto += () => SendPredictedMessage(new ReagentGrinderToggleAutoModeMessage());
        _menu.OnGrind += () => SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Grind));
        _menu.OnJuice += () => SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Juice));
        _menu.OnEjectAll += () => SendPredictedMessage(new ReagentGrinderEjectChamberAllMessage());
        _menu.OnEjectBeaker += () => SendPredictedMessage(new ItemSlotButtonPressedEvent(ReagentGrinderComponent.BeakerSlotId));
        _menu.OnEjectChamber += uid => SendPredictedMessage(new ReagentGrinderEjectChamberContentMessage(EntMan.GetNetEntity(uid)));
    }

    public override void Update()
    {
        base.Update();

        _menu?.UpdateUi();
    }
}

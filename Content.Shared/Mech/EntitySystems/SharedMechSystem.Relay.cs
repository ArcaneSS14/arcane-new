using Content.Shared.Interaction.Events;
using Content.Shared.Mech.Components;
using Content.Shared._Arcane.Mech; // Arcane

using Content.Shared.Weapons.Ranged.Events; // Arcane

namespace Content.Shared.Mech.EntitySystems;

public abstract partial class SharedMechSystem
{
    private void InitializeRelay()
    {
        SubscribeLocalEvent<MechComponent, GettingAttackedAttemptEvent>(RelayRefToPilot);
        SubscribeLocalEvent<MechComponent, ShotAttemptedEvent>(RelayShotToOperator); // Arcane
    }

    // Arcane-Start
    private void RelayShotToOperator(Entity<MechComponent> mech, ref ShotAttemptedEvent args)
    {
        if (GetEquipmentOperator(mech) is not { } operatorUid)
        {
            if (HasComp<MechCrewComponent>(mech))
                args.Cancel();
            return;
        }

        var ev = new MechPilotRelayedEvent<ShotAttemptedEvent>(args);
        RaiseLocalEvent(operatorUid, ref ev);
        args = ev.Args;
    }
    // Arcane-End

    private void RelayToPilot<T>(Entity<MechComponent> uid, T args) where T : class
    {
        if (uid.Comp.PilotSlot?.ContainedEntity is not { } pilot) // Arcane-Edit: Guard an uninitialized PilotSlot
            return;

        var ev = new MechPilotRelayedEvent<T>(args);

        RaiseLocalEvent(pilot, ref ev);
    }

    private void RelayRefToPilot<T>(Entity<MechComponent> uid, ref T args) where T :struct
    {
        if (uid.Comp.PilotSlot?.ContainedEntity is not { } pilot) // Arcane-Edit: Guard an uninitialized PilotSlot
            return;

        var ev = new MechPilotRelayedEvent<T>(args);

        RaiseLocalEvent(pilot, ref ev);

        args = ev.Args;
    }
}

[ByRefEvent]
public record struct MechPilotRelayedEvent<TEvent>(TEvent Args)
{
    public TEvent Args = Args;
}

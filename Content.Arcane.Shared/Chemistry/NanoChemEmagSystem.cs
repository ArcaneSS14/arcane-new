using Content.Shared.Emag.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Wires;

namespace Content.Arcane.Shared.Chemistry;

/// <summary>
/// Marks a sequencer interaction as handled in prediction; the server controls catalog access.
/// </summary>
public sealed partial class NanoChemEmagSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedWiresSystem _wires = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NanoChemComponent, GotEmaggedEvent>(OnEmagged);
    }

    private void OnEmagged(Entity<NanoChemComponent> ent, ref GotEmaggedEvent args)
    {
        if (!Transform(ent.Owner).Anchored || !_power.IsPowered(ent.Owner) || _wires.IsPanelOpen(ent.Owner)
            || !_emag.CompareFlag(args.Type, EmagType.Interaction)
            || _emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        args.Handled = true;
        var unlocked = new NanoChemUnlockedEvent();
        RaiseLocalEvent(ent.Owner, ref unlocked);
    }
}

/// <summary>
/// Reports an accepted sequencer interaction before the emag system records its flag.
/// </summary>
[ByRefEvent]
public readonly record struct NanoChemUnlockedEvent;

using Content.Arcane.Shared.Sprinting;
using Content.Trauma.Common.MartialArts;

namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Interrupts the target's active sprint when a grab combo attack lands.
/// </summary>
public sealed partial class CapoeiraSprintInterruptSystem : EntitySystem
{
    [Dependency] private SharedSprintingSystem _sprinting = default!;

    [SubscribeLocalEvent]
    private void OnComboAttack(Entity<CapoeiraSprintInterruptComponent> ent, ref ComboAttackPerformedEvent args)
    {
        if (args.Type != ComboAttackType.Grab || args.Performer == args.Target)
            return;

        if (!TryComp<SprinterComponent>(args.Target, out var sprinter) || !sprinter.IsSprinting)
            return;

        _sprinting.ToggleSprint(args.Target, sprinter, false);
    }
}

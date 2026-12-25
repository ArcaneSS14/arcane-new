using Content.Shared._Arcane.Administration;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Prototypes;

namespace Content.Shared.Chemistry.EntitySystems;

public sealed partial class InjectorSystem
{
    [Dependency] private PunishmentRestrictionChecksSystem _punishment = default!;

    private bool BlockPunishmentInjector(Entity<InjectorComponent> injector, EntityUid user, EntityUid target)
    {
        if (user == target || !_punishment.IsHardRestricted(user))
            return false;

        // Drawing reagents from an ordinary container remains available; blood and all outgoing injections do not.
        return (HasComp<BloodstreamComponent>(target) ||
            ProtoMan.Resolve(injector.Comp.ActiveModeProtoId, out var mode) && mode.Behavior.HasFlag(InjectorBehavior.Inject)) &&
            _punishment.BlockAction(user);
    }
}

using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Wires;

namespace Content.Arcane.Shared.Chemistry;

/// <summary>
/// Applies the same service-panel rules during interaction prediction and authoritative execution.
/// </summary>
public sealed partial class NanoChemMaintenanceSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    private static readonly ProtoId<AccessLevelPrototype> ChemistryAccess = "Chemistry";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NanoChemComponent, AttemptChangePanelEvent>(OnMaintenanceAttempt);
    }

    /// <summary>
    /// Checks the operator's current access providers for the Chemistry tag.
    /// </summary>
    public bool HasChemistryAccess(EntityUid actor) => _access.FindAccessTags(actor).Contains(ChemistryAccess);

    private void OnMaintenanceAttempt(Entity<NanoChemComponent> ent, ref AttemptChangePanelEvent args)
    {
        // System-initiated transitions (for example, closing when power returns) have no actor.
        if (args.User is { } actor && ((!args.Open && _power.IsPowered(ent.Owner)) || !HasChemistryAccess(actor)))
            args.Cancelled = true;
    }
}

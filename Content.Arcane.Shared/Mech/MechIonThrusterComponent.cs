using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Mech.Components;
using Content.Shared.Movement.Events;
using Robust.Shared.GameStates;

namespace Content.Arcane.Shared.Mech;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MechIonThrusterComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    [DataField]
    public FixedPoint2 EnergyPerTile = 12;

    public float PoweredDistance;
}

public sealed partial class SharedMechIonThrusterSystem : EntitySystem
{
    [Dependency] private SharedGravitySystem _gravity = default!;

    public override void Initialize()
        => SubscribeLocalEvent<MechComponent, CanWeightlessMoveEvent>(OnWeightlessMove);

    private void OnWeightlessMove(Entity<MechComponent> ent, ref CanWeightlessMoveEvent args)
    {
        if (!args.CanMove && GetDrive(ent) != null)
            args.CanMove = true;
    }

    public Entity<MechIonThrusterComponent>? GetDrive(Entity<MechComponent> mech)
    {
        if (mech.Comp.Broken || mech.Comp.Integrity <= 0 ||
            mech.Comp.PilotSlot?.ContainedEntity == null || mech.Comp.EquipmentContainer == null ||
            mech.Comp.Energy <= 0 || !_gravity.IsWeightless(mech.Owner))
            return null;

        foreach (var equipment in mech.Comp.EquipmentContainer.ContainedEntities)
        {
            if (TryComp<MechIonThrusterComponent>(equipment, out var drive) && drive.Enabled &&
                mech.Comp.Energy >= drive.EnergyPerTile)
                return (equipment, drive);
        }

        return null;
    }
}

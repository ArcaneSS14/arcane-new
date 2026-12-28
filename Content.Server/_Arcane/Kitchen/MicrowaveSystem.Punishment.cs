using Content.Server.Kitchen.Components;
using Content.Shared._Arcane.Administration;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.PowerCell;

namespace Content.Server.Kitchen.EntitySystems;

public sealed partial class MicrowaveSystem
{
    [Dependency] private PunishmentRestrictionChecksSystem _punishment = default!;
    [Dependency] private PowerCellSystem _powerCells = default!;

    private bool IsDangerousPunishmentMicrowaveItem(EntityUid item)
    {
        if (_tag.HasTag(item, MetalTag) || HasComp<ExplosiveComponent>(item) ||
            TryComp<RiggableComponent>(item, out var riggable) && riggable.IsRigged ||
            TryComp<GasTankComponent>(item, out var tank) && PunishmentRestrictionChecksSystem.HasDangerousGas(tank.Air))
            return true;

        // BeingMicrowavedEvent is also relayed to an item's installed power cell.
        return _powerCells.TryGetBatteryFromSlot(item, out var battery) &&
            TryComp<RiggableComponent>(battery.Value, out var cell) && cell.IsRigged;
    }

    private bool BlockPunishmentCooking(MicrowaveComponent microwave, EntityUid? user)
    {
        if (user is not { } actor || !_punishment.IsHardRestricted(actor))
            return false;

        foreach (var item in microwave.Storage.ContainedEntities)
        {
            if (IsDangerousPunishmentMicrowaveItem(item))
                return _punishment.BlockAction(actor);
        }
        return false;
    }
}

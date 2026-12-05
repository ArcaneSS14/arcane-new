// Arcane-Start
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared.Containers.ItemSlots;

public sealed partial class ItemSlotsSystem
{
    [Dependency] private SharedStorageSystem _slotVisualStorage = default!;
    [Dependency] private SharedTransformSystem _slotVisualTransform = default!;
    [Dependency] private INetManager _slotVisualNet = default!;

    private (EntityCoordinates Initial, Angle Rotation) GetSlotInsertionOrigin(EntityUid user, EntityUid item)
    {
        var userXform = Transform(user);
        var itemXform = Transform(item);
        var position = _slotVisualTransform.GetMapCoordinates(item, xform: itemXform);
        if (position.MapId != userXform.MapID)
            return (EntityCoordinates.Invalid, default);

        var parent = userXform.ParentUid.IsValid() ? userXform.ParentUid : user;
        return (_slotVisualTransform.ToCoordinates(parent, position), itemXform.LocalRotation);
    }
}
// Arcane-End

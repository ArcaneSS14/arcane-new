using Content.Server.Atmos.EntitySystems;
using Content.Shared.IgnitionSource;
using Content.Shared._Arcane.Administration; // Arcane

namespace Content.Server.IgnitionSource;

public sealed partial class IgnitionSourceSystem : SharedIgnitionSourceSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PunishmentRestrictionChecksSystem _punishment = default!; // Arcane

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<IgnitionSourceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.Ignited)
                continue;

            // Arcane-Start
            if (HasRestrictedHolder(xform))
                continue;
            // Arcane-End
            if (xform.GridUid is { } gridUid)
            {
                var position = _transform.GetGridOrMapTilePosition(uid, xform);
                // TODO: Should this be happening every single tick?
                _atmosphere.HotspotExpose(gridUid, position, comp.Temperature, 50, uid, true);
            }
        }
    }

    // Arcane-Start
    private bool HasRestrictedHolder(TransformComponent xform)
    {
        var parent = xform.ParentUid;
        while (parent != xform.GridUid && parent != xform.MapUid && TryComp(parent, out TransformComponent? holder))
        {
            if (_punishment.IsHardRestricted(parent))
                return true;
            parent = holder.ParentUid;
        }
        return false;
    }
    // Arcane-End
}

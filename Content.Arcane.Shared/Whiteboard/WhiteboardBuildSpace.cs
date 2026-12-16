using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using Content.Shared.Maps;
using Content.Shared.Physics;
using JetBrains.Annotations;
using Robust.Shared.Map;

namespace Content.Arcane.Shared.Whiteboard;

/// <summary>
/// Validates both tiles covered by the stand, including the tile one local unit east of its origin.
/// </summary>
[UsedImplicitly, DataDefinition]
public sealed partial class WhiteboardBuildSpace : IConstructionCondition
{
    public bool RecheckOnCompletion => true;

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        if (!IoCManager.Resolve<IEntityManager>().TrySystem<TurfSystem>(out var turf))
            return false;

        var standOffset = direction.ToAngle().RotateVec(Vector2.UnitX);
        return turf.IsSturdyFloorClear(location, CollisionGroup.MachineMask) &&
               turf.IsSturdyFloorClear(location.Offset(standOffset), CollisionGroup.MachineMask);
    }

    public ConstructionGuideEntry GenerateGuideEntry() => new()
    {
        Localization = "whiteboard-craft-clear-floor",
    };
}

using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using JetBrains.Annotations;
using Robust.Shared.Map;

namespace Content.Arcane.Shared.Whiteboard;

/// <summary>
/// Validates both tiles covered by the stand, including the tile one local unit east of its origin.
/// </summary>
[UsedImplicitly, DataDefinition]
public sealed partial class WhiteboardBuildSpace : IConstructionCondition
{
    private readonly TileNotBlocked _floor = new();

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        var standOffset = direction.ToAngle().RotateVec(Vector2.UnitX);
        return _floor.Condition(user, location, direction) &&
               _floor.Condition(user, location.Offset(standOffset), direction);
    }

    public ConstructionGuideEntry GenerateGuideEntry() => new()
    {
        Localization = "whiteboard-craft-clear-floor",
    };
}

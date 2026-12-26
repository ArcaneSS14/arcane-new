using Content.Shared.AlertLevel;
using Content.Shared.Station.Systems;
using Content.Shared.Store;

namespace Content.Arcane.Server.Store;

/// <summary>
/// Checks the current alert on the station that owns the store, including at purchase time.
/// </summary>
public sealed partial class StoreAlertLevelCondition : ListingCondition
{
    /// <summary>
    /// Alert levels at which this listing may be purchased.
    /// </summary>
    [DataField(required: true)]
    public HashSet<ProtoId<AlertLevelPrototype>> Levels = new();

    public override bool Condition(ListingConditionArgs args)
    {
        var entities = args.EntityManager;
        var station = entities.System<StationSystem>().GetOwningStation(args.StoreEntity);
        return station != null
            && entities.System<AlertLevelSystem>().TryGetLevel(station.Value, out var level)
            && Levels.Contains(level.Value);
    }
}

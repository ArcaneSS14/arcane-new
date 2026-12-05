using Content.Arcane.Common.ItemAnimations;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Player;

namespace Content.Arcane.Server.ItemAnimations;

/// <summary>
/// Captures a material's appearance after an accepted transfer and before the source is removed.
/// </summary>
public sealed partial class ConsumedMaterialAnimationSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MaterialInsertionVisualEvent>(OnInserted);
    }

    private void OnInserted(ref MaterialInsertionVisualEvent args)
    {
        var (initial, rotation) = _storage.GetConsumedInsertionOrigin(args.Receiver, args.Item, args.User);
        if (!initial.IsValid(EntityManager) || MetaData(args.Item).EntityPrototype is not { } prototype)
            return;

        var state = TryComp<AppearanceComponent>(args.Item, out var appearance)
            ? EntityManager.GetComponentState(EntityManager.EventBus, appearance, null, default) as AppearanceComponentState
            : null;
        RaiseNetworkEvent(new ConsumedMaterialAnimationEvent(GetNetEntity(args.Receiver), prototype.ID,
            GetNetCoordinates(initial), rotation, state), Filter.Pvs(args.Receiver));
    }
}

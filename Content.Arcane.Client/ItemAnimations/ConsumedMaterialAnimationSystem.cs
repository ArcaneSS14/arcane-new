using Content.Arcane.Common.CCVar;
using Content.Arcane.Common.ItemAnimations;
using Content.Client.Animations;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Reconstructs a consumed item's visual snapshot without retaining a server entity.
/// </summary>
public sealed partial class ConsumedMaterialAnimationSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private EntityPickupAnimationSystem _pickup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<ConsumedMaterialAnimationEvent>(OnInserted);
    }

    private void OnInserted(ConsumedMaterialAnimationEvent args)
    {
        if (!_cfg.GetCVar(ArcaneCVars.ItemAnimations) ||
            !TryGetEntity(args.Receiver, out var receiver) || !TryComp<TransformComponent>(receiver, out var xform))
            return;

        var initial = GetCoordinates(args.Initial);
        var final = _transform.GetMapCoordinates(receiver.Value, xform);
        if (!initial.IsValid(EntityManager) || _transform.ToMapCoordinates(initial).MapId != final.MapId)
            return;

        // The source no longer exists in the received game state. Like the engine's prototype
        // texture helper, use a nullspace dummy for its visualizers and delete it synchronously.
        var source = Spawn(args.Prototype, MapCoordinates.Nullspace);
        try
        {
            if (args.Appearance is { } appearance)
                foreach (var (key, value) in appearance.Data)
                    _appearance.SetData(source, key, value);

            var end = Vector2.Transform(final.Position, _transform.GetInvWorldMatrix(initial.EntityId));
            _pickup.AnimateEntityPickup(source, initial, end, args.Rotation, receiver, inserting: true);
        }
        finally
        {
            Del(source);
        }
    }
}

using Content.Arcane.Shared.ItemAnimations;
using Content.Client.Animations;
using Content.Shared.Item;
using Robust.Client.Graphics;
using Content.Arcane.Common.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Containers;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Selects the TG-style trajectory and sprite tracks for the existing pickup animation.
/// </summary>
public sealed partial class ItemPickupProfileSystem : EntitySystem
{
    [Dependency] private BagRustleSystem _bags = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private AppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ItemComponent, PickupAnimationProfileEvent>(OnProfile);
    }

    private void OnProfile(Entity<ItemComponent> ent, ref PickupAnimationProfileEvent args)
    {
        if (args.Storage is { } storage && args.Inserting && _bags.OnPerson(storage) &&
            !(TryComp<BagRustleComponent>(storage, out var feedback) && feedback.AnimateCarriedInsertion))
        {
            args.Suppress = true;
            return;
        }

        if (!_cfg.GetCVar(ArcaneCVars.ItemAnimations))
        {
            args.Suppress = true;
            return;
        }
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        // Network appearance may still be queued when a fresh item is picked up. Apply it
        // before capturing tracks and sprite layers, including liquid fill and stack count.
        if (TryComp<AppearanceComponent>(ent, out var appearance))
            _appearance.OnChangeData(ent, sprite, appearance);

        // Inventory icons have no facing of their own. Retain only the hop's +/-30 degree sprite turn.
        args.Upright = args.FromInventory && !args.Inserting;
        var start = args.Initial.Position;
        var end = args.Final;
        var side = _random.Next(2) == 0 ? -1f : 1f;
        var inPlace = Vector2.DistanceSquared(start, end) < 0.01f;
        if (inPlace)
        {
            // TG's pixel offsets are screen-aligned; a rotated grid must not turn the hop sideways.
            var offsetRotation = -_transform.GetWorldRotation(args.Initial.EntityId) - _eye.CurrentEye.Rotation;
            // Choose the side independently of the fixed +/-30 degree turn: TG's four combinations.
            var horizontal = (_random.Next(2) == 0 ? -1f : 1f) * 6f / 32f;
            start += offsetRotation.RotateVec(new Vector2(horizontal, 0));
            end += offsetRotation.RotateVec(new Vector2(0, 10f / 32f));
            // Play does not apply property tracks until the next frame.
            args.Initial = args.Initial.WithPosition(start);
        }

        // Moving bounds must not swap the clone and a floor container during the flight.
        if (args.Storage is { } container && HasComp<ItemComponent>(container) &&
            !_containers.TryGetContainingContainer(container, out _) &&
            TryComp<SpriteComponent>(container, out var containerSprite) && containerSprite.Visible &&
            containerSprite.DrawDepth == (int) Content.Shared.DrawDepth.DrawDepth.Items)
            args.DrawDepth = containerSprite.DrawDepth - 1;

        args.Animation = EntityPickupAnimationSystem.CreateAnimation(start, end, sprite.Scale, sprite.Rotation, sprite.Color, side,
            fadeOnArrival: args.Inserting || !inPlace,
            settleGrowth: !args.FromInventory,
            movementDuration: args.Inserting ? 0.35 : 0.3);
    }
}

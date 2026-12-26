using Content.Shared.EntityEffects;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;

namespace Content.Arcane.Shared.MartialArts;

public sealed partial class CapoeiraSlowdownEntityEffectSystem : EntityEffectSystem<MovementSpeedModifierComponent, CapoeiraSlowdown>
{
    [Dependency] private MovementModStatusSystem _movement = default!;

    private static readonly EntProtoId Slowdown = "CircleKickSlowdownStatusEffect";

    protected override void Effect(Entity<MovementSpeedModifierComponent> entity, ref EntityEffectEvent<CapoeiraSlowdown> args)
    {
        var multiplier = 1f / MathF.Max(1f, args.Scale);
        _movement.TryUpdateMovementSpeedModDuration(entity, Slowdown, args.Effect.Time * args.Scale, multiplier);
    }
}

using System.Linq;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;

namespace Content.Arcane.Shared.GuardShepherd;

[RegisterComponent]
public sealed partial class GuardShepherdHeavyStrikeComponent : Component;

public sealed partial class GuardShepherdHeavyStrikeSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    [SubscribeLocalEvent]
    private void OnMeleeHit(Entity<GuardShepherdHeavyStrikeComponent> ent, ref MeleeHitEvent args)
    {
        if (args.Handled || !args.IsHit || args.Direction == null || args.HitEntities.Count == 0)
            return;

        // The stamina hit is handled separately. Skip the default physical damage and keep the hit sound.
        args.Handled = true;
        if (TryComp<MeleeWeaponComponent>(ent, out var melee) && melee.HitSound is { } sound)
        {
            var coordinates = Transform(args.HitEntities.First()).Coordinates;
            _audio.PlayPredicted(sound, coordinates, args.User, sound.Params.WithVariation(MeleeSoundSystem.DamagePitchVariation));
        }
    }
}

using Content.Goobstation.Common.Traits.Components;
using Content.Goobstation.Shared.Traits.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.Effects;
using Content.Shared.Interaction.Events;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Traits;

public sealed partial class SocialAnxietyRetaliationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedColorFlashEffectSystem _flash = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SocialAnxietyComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<SocialAnxietyComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SocialAnxietyRetaliationComponent, InteractionSuccessEvent>(OnHug,
            after: [typeof(SocialAnxietySystem)]);
    }

    private void OnInit(Entity<SocialAnxietyComponent> ent, ref ComponentInit args)
        => EnsureComp<SocialAnxietyRetaliationComponent>(ent);

    private void OnShutdown(Entity<SocialAnxietyComponent> ent, ref ComponentShutdown args)
        => RemCompDeferred<SocialAnxietyRetaliationComponent>(ent);

    private void OnHug(Entity<SocialAnxietyRetaliationComponent> ent, ref InteractionSuccessEvent args)
    {
        if (!HasComp<SocialAnxietyComponent>(ent) || args.User == ent.Owner || TerminatingOrDeleted(args.User))
            return;

        var repeated = _timing.CurTime < ent.Comp.WindowUntil;
        if (!repeated)
            ent.Comp.WindowUntil = _timing.CurTime + ent.Comp.Window;
        else if (!_random.Prob(ent.Comp.RepeatChance))
            return;

        var damage = _melee.GetDamage(ent, ent) *
                     (repeated ? ent.Comp.RepeatDamageMultiplier : ent.Comp.FirstDamageMultiplier);
        var target = repeated ? ent.Comp.RepeatTarget : ent.Comp.FirstTarget;
        if (_damage.TryChangeDamage(args.User, damage, out var applied, origin: ent, targetPart: target, canMiss: false) &&
            applied.GetTotal() > 0)
            _flash.RaiseEffect(Color.Red, new List<EntityUid> { args.User }, Filter.Pvs(args.User));
    }
}

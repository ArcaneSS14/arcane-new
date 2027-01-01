using Content.Goobstation.Server.Emoting;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Tag;
using Content.Trauma.Shared.Areas;

namespace Content.Arcane.Server.Emoting;

/// <summary>
/// Applies Arcane's zone-specific punishment after the vocal emote spam threshold triggers.
/// </summary>
public sealed partial class EmoteSpamPunishmentSystem : EntitySystem
{
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private BodyPartSystem _parts = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<DepartmentPrototype> Security = "Security";
    private static readonly ProtoId<TagPrototype> ProtectedArea = "AreaSecuritySmiteProtection";
    private static readonly ProtoId<DamageTypePrototype> Shock = "Shock";
    private static readonly TimeSpan CritDuration = TimeSpan.FromSeconds(8);
    private static readonly FixedPoint2 MinimumShock = 50;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VocalEmoteSpamPunishmentEvent>(OnPunishment);
    }

    private void OnPunishment(ref VocalEmoteSpamPunishmentEvent args)
    {
        var uid = args.Target;
        if (TerminatingOrDeleted(uid) || HasComp<GodmodeComponent>(uid) || !TryComp(uid, out TransformComponent? xform))
            return;

        var area = _areas.GetArea(xform.Coordinates);
        var security = area is { } room &&
            (_areas.GetAreaDepartment(room) == Security || _tags.HasTag(room, ProtectedArea));

        if (!security)
            ApplyShock(uid);

        if (!TerminatingOrDeleted(uid) && !_mobState.IsDead(uid))
            _stamina.ForceStamCrit(uid, CritDuration);
    }

    private void ApplyShock(EntityUid uid)
    {
        if (!HasComp<DamageableComponent>(uid))
            return;

        var amount = MinimumShock;
        if (_thresholds.TryGetThresholdForState(uid, MobState.SoftCrit, out var threshold))
            amount = FixedPoint2.Max(amount, threshold.Value - _thresholds.CheckVitalDamage(uid));

        var target = _parts.FindBodyPart(uid, BodyPartType.Head)?.Owner
            ?? _parts.FindBodyPart(uid, BodyPartType.Torso)?.Owner
            ?? uid;

        // Avoid wounds and anatomical destruction from the punishment itself.
        var damage = new DamageSpecifier(_prototypes.Index(Shock), amount)
        {
            Flags = DamageSpecifier.DamageFlags.NoWounds | DamageSpecifier.DamageFlags.NoDestruction | DamageSpecifier.DamageFlags.NoParry
        };
        _damage.ChangeDamage(target, damage, ignoreResistances: true, ignoreGlobalModifiers: true, ignoreBlockers: true, canMiss: false);
    }
}

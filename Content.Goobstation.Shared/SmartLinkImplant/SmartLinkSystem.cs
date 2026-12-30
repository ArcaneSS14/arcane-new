// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Ranged;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Shared.Body;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared.SmartLinkImplant;

public sealed partial class SmartLinkSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private BodyPartSystem _part = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SmartLinkArmComponent, ComponentInit>(OnInit);
        // Arcane-Edit-Start
        SubscribeLocalEvent<BodyComponent, OrganInsertedIntoEvent>(OnAttach);
        SubscribeLocalEvent<BodyComponent, OrganRemovedFromEvent>(OnRemove);
        // Arcane-Edit-End

        SubscribeLocalEvent<SmartLinkComponent, AmmoShotUserEvent>(OnShot);
    }

    // Arcane-Edit-Start
    private void OnInit(Entity<SmartLinkArmComponent> ent, ref ComponentInit args)
    {
        if (_body.GetBody(ent.Owner) is { } body)
            UpdateComp(body);
    }

    private void OnAttach(Entity<BodyComponent> ent, ref OrganInsertedIntoEvent args)
    {
        // The body container has already changed, even before the organ receives its own event.
        if (TryComp<BodyPartComponent>(args.Organ, out var part) && part.PartType == BodyPartType.Hand)
            UpdateComp(ent);
    }

    private void OnRemove(Entity<BodyComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (TryComp<BodyPartComponent>(args.Organ, out var part) && part.PartType == BodyPartType.Hand)
            UpdateComp(ent);
    }

    private void UpdateComp(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || _timing.ApplyingState)
            return;

        var hands = _part.GetBodyParts(body, BodyPartType.Hand);
        // An ordinary replacement hand must revoke the effect, even when it has no SmartLink marker.
        if (hands.Count == 0)
        {
            RemComp<SmartLinkComponent>(body);
            return;
        }

        foreach (var hand in hands)
        {
            if (HasComp<SmartLinkArmComponent>(hand))
                continue;

            RemComp<SmartLinkComponent>(body);
            return;
        }

        EnsureComp<SmartLinkComponent>(body);
    }
    // Arcane-Edit-End

    private void OnShot(Entity<SmartLinkComponent> ent, ref AmmoShotUserEvent args)
    {
        var (uid, comp) = ent;

        if (!TryComp(args.Gun, out GunComponent? gun) || gun.Target == null)
            return;

        if (gun.Target == Transform(uid).ParentUid)
            return;

        foreach (var projectile in args.FiredProjectiles)
        {
            if (HasComp<SmartLinkBlacklistComponent>(projectile))
                continue;

            var homing = EnsureComp<DelayedHomingProjectileComponent>(projectile);
            homing.HomingStart = _timing.CurTime + TimeSpan.FromSeconds(0.35f);
            homing.Target = gun.Target.Value;
            Dirty(projectile, homing);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<DelayedHomingProjectileComponent>();
        while (query.MoveNext(out var ent, out var comp))
        {
            if (_timing.CurTime < comp.HomingStart)
                continue;

            var homing = EnsureComp<DelayedHomingProjectileComponent>(ent);
            homing.Target = comp.Target;
            RemCompDeferred<DelayedHomingProjectileComponent>(ent);
        }
    }
}

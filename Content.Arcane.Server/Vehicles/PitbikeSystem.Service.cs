using Content.Arcane.Shared.Vehicles;
using Content.Goobstation.Shared.Vehicles;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Arcane.Server.Vehicles;

internal enum PitbikeServiceStep : byte
{
    Closed,
    CoverOpen,
    MountsLoose,
    Removed,
    ReplacementSeated,
    MountsTight,
}

public sealed partial class PitbikeSystem
{
    [Dependency] private IRobustRandom _serviceRandom = default!;
    [Dependency] private SharedToolSystem _serviceTools = default!;
    [Dependency] private SharedHandsSystem _serviceHands = default!;

    private static readonly ProtoId<ToolQualityPrototype> ServiceScrewdriver = "Screwing";
    private static readonly ProtoId<ToolQualityPrototype> ServiceWrench = "Anchoring";
    private static readonly (EntProtoId Replacement, EntProtoId Broken, LocId Name)[] ServiceParts =
    [
        ("ArcanePitbikeEngine", "ArcanePitbikeBrokenEngine", "pitbike-part-engine"),
        ("ArcanePitbikeFork", "ArcanePitbikeBrokenFork", "pitbike-part-fork"),
        ("ArcanePitbikeFrontWheel", "ArcanePitbikeBrokenFrontWheel", "pitbike-part-front-wheel"),
        ("ArcanePitbikeRearWheel", "ArcanePitbikeBrokenRearWheel", "pitbike-part-rear-wheel"),
    ];

    private const float ServiceDelay = 1.5f;
    private const float MaxServiceSpeedSquared = 0.09f;

    private void InitializeService()
    {
        SubscribeLocalEvent<PitbikeImpactComponent, InteractUsingEvent>(OnServiceInteract);
        SubscribeLocalEvent<PitbikeImpactComponent, PitbikeServiceDoAfterEvent>(OnServiceComplete);
        SubscribeLocalEvent<PitbikeImpactComponent, ExaminedEvent>(OnServiceExamined);
    }

    private void ApplyPartImpact(Entity<PitbikeImpactComponent> bike, float damage)
    {
        if (damage <= 0f)
            return;

        bike.Comp.PartImpactDamage += damage;
        if (bike.Comp.PartImpactDamage < bike.Comp.PartDamageLimit)
            return;

        bike.Comp.PartImpactDamage = 0f;
        Span<int> candidates = stackalloc int[ServiceParts.Length];
        var count = 0;
        for (var i = 0; i < ServiceParts.Length; i++)
        {
            if ((bike.Comp.BrokenParts & (1 << i)) == 0)
                candidates[count++] = i;
        }

        if (count != 0)
            bike.Comp.BrokenParts |= 1 << candidates[_serviceRandom.Next(count)];
    }

    private int GetServicePart(PitbikeImpactComponent impact)
    {
        if (impact.ServicePart >= 0)
            return impact.ServicePart;

        for (var i = 0; i < ServiceParts.Length; i++)
        {
            if ((impact.BrokenParts & (1 << i)) != 0)
                return i;
        }

        return -1;
    }

    private bool CanService(EntityUid bike)
    {
        return TryComp<VehicleComponent>(bike, out var vehicle)
            && !vehicle.EngineRunning && vehicle.Driver is null
            && TryComp<StrapComponent>(bike, out var strap) && strap.BuckledEntities.Count == 0
            && (!TryComp<PhysicsComponent>(bike, out var physics)
                || physics.LinearVelocity.LengthSquared() <= MaxServiceSpeedSquared);
    }

    private void OnServiceInteract(Entity<PitbikeImpactComponent> bike, ref InteractUsingEvent args)
    {
        if (args.Handled || bike.Comp.BrokenParts == 0)
            return;

        var screwdriver = _serviceTools.HasAllQualities(args.Used, [ServiceScrewdriver]);
        var wrench = _serviceTools.HasAllQualities(args.Used, [ServiceWrench]);
        var prototype = MetaData(args.Used).EntityPrototype?.ID;
        if (!screwdriver && !wrench && !Array.Exists(ServiceParts, part => part.Replacement.Id == prototype))
            return;

        args.Handled = true;
        if (!CanService(bike.Owner))
        {
            _popup.PopupEntity(Loc.GetString("pitbike-service-park"), bike.Owner, args.User);
            return;
        }

        var part = GetServicePart(bike.Comp);
        if (part < 0)
            return;

        var action = new PitbikeServiceDoAfterEvent(bike.Comp.ServiceRevision);
        if (bike.Comp.ServiceStep == PitbikeServiceStep.Removed)
        {
            if (prototype != ServiceParts[part].Replacement.Id)
            {
                _popup.PopupEntity(Loc.GetString("pitbike-service-wrong-part",
                    ("part", Loc.GetString(ServiceParts[part].Name))), bike.Owner, args.User);
                return;
            }

            var install = new DoAfterArgs(EntityManager, args.User, ServiceDelay, action, bike.Owner,
                target: bike.Owner, used: args.Used)
            {
                BreakOnDamage = true,
                BreakOnMove = true,
                NeedHand = true,
            };
            _doAfter.TryStartDoAfter(install);
            return;
        }

        var needsScrewdriver = bike.Comp.ServiceStep is PitbikeServiceStep.Closed or PitbikeServiceStep.MountsTight;
        if (needsScrewdriver ? !screwdriver : !wrench)
        {
            _popup.PopupEntity(Loc.GetString("pitbike-service-wrong-tool"), bike.Owner, args.User);
            return;
        }

        var quality = needsScrewdriver ? ServiceScrewdriver : ServiceWrench;
        _serviceTools.UseTool(args.Used, args.User, bike.Owner, ServiceDelay, quality, action);
    }

    private void OnServiceComplete(Entity<PitbikeImpactComponent> bike, ref PitbikeServiceDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Revision != bike.Comp.ServiceRevision
            || args.Used is not { } used || TerminatingOrDeleted(used)
            || !_serviceHands.IsHolding(args.User, used) || !CanService(bike.Owner)
            || !_actionBlocker.CanInteract(args.User, bike.Owner)
            || !_interaction.InRangeUnobstructed(args.User, bike.Owner))
            return;

        var part = GetServicePart(bike.Comp);
        if (part < 0)
            return;

        switch (bike.Comp.ServiceStep)
        {
            case PitbikeServiceStep.Closed:
                bike.Comp.ServicePart = part;
                bike.Comp.ServiceStep = PitbikeServiceStep.CoverOpen;
                break;
            case PitbikeServiceStep.CoverOpen:
                bike.Comp.ServiceStep = PitbikeServiceStep.MountsLoose;
                break;
            case PitbikeServiceStep.MountsLoose:
                bike.Comp.ServiceStep = PitbikeServiceStep.Removed;
                SpawnAtPosition(ServiceParts[part].Broken, Transform(bike.Owner).Coordinates);
                break;
            case PitbikeServiceStep.Removed:
                if (MetaData(used).EntityPrototype?.ID != ServiceParts[part].Replacement.Id)
                    return;

                bike.Comp.ServiceStep = PitbikeServiceStep.ReplacementSeated;
                Del(used);
                break;
            case PitbikeServiceStep.ReplacementSeated:
                bike.Comp.ServiceStep = PitbikeServiceStep.MountsTight;
                break;
            case PitbikeServiceStep.MountsTight:
                bike.Comp.BrokenParts &= ~(1 << part);
                bike.Comp.ServicePart = -1;
                bike.Comp.ServiceStep = PitbikeServiceStep.Closed;
                _popup.PopupEntity(Loc.GetString("pitbike-service-finished"), bike.Owner, args.User);
                break;
        }

        bike.Comp.ServiceRevision++;
        args.Handled = true;
    }

    private void OnServiceExamined(Entity<PitbikeImpactComponent> bike, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        for (var i = 0; i < ServiceParts.Length; i++)
        {
            if ((bike.Comp.BrokenParts & (1 << i)) == 0)
                continue;

            LocId status = i == bike.Comp.ServicePart ? bike.Comp.ServiceStep switch
            {
                PitbikeServiceStep.CoverOpen => "pitbike-service-cover-open",
                PitbikeServiceStep.MountsLoose => "pitbike-service-mounts-loose",
                PitbikeServiceStep.Removed => "pitbike-service-part-removed",
                PitbikeServiceStep.ReplacementSeated => "pitbike-service-part-seated",
                PitbikeServiceStep.MountsTight => "pitbike-service-mounts-tight",
                _ => "pitbike-service-part-damaged",
            } : "pitbike-service-part-damaged";

            args.PushText(Loc.GetString(status, ("part", Loc.GetString(ServiceParts[i].Name))));
        }
    }
}

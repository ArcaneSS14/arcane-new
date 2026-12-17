using System.Numerics;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    private static readonly EntProtoId<OrganComponent> HumanTailPrototype = "OrganHumanTail";

    [Dependency] private INetManager _tailNet = default!;
    [Dependency] private BodySystem _tailBody = default!;

    private void PrepareProfileHumanTail(EntityUid target, HumanoidCharacterProfile profile)
    {
        if (!HasComp<OptionalHumanTailComponent>(target) || profile.Species != HumanoidCharacterProfile.DefaultSpecies)
            return;

        var hasTail = profile.Appearance.Markings.TryGetValue(OptionalHumanTailComponent.Category, out var tail) &&
            tail.TryGetValue(HumanoidVisualLayers.Tail, out var markings) && markings.Count > 0;
        PrepareHumanTail(target, hasTail);
    }

    private void PrepareCopiedHumanTail(EntityUid source, EntityUid target)
    {
        if (HasComp<OptionalHumanTailComponent>(target))
            PrepareHumanTail(target, _tailBody.GetOrgan(source, OptionalHumanTailComponent.Category) is not null);
    }

    private void PrepareHumanTail(EntityUid target, bool hasTail)
    {
        if (_tailNet.IsClient || !HasComp<BodyComponent>(target))
            return;

        // Only a new body takes its anatomy from its appearance. Applying a profile again
        // must never replace a surgically removed tail.
        RemComp<OptionalHumanTailComponent>(target);
        if (!hasTail || _tailBody.GetOrgan(target, OptionalHumanTailComponent.Category) is not null)
            return;

        var tail = SpawnAttachedTo(HumanTailPrototype, new EntityCoordinates(target, Vector2.Zero));
        if (!_tailBody.InsertOrgan(target, tail))
            Del(tail);
    }
}

using System.Linq;
using Content.Client.Humanoid;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Body;

public sealed partial class VisualBodySystem
{
    // Ownership prevents a late removal of an old graft from removing the layer already drawn by its replacement.
    private readonly Dictionary<EntityUid, Dictionary<ProtoId<MarkingPrototype>, EntityUid>> _arcanaLayerOwners = new();

    public override void Shutdown()
    {
        _arcanaLayerOwners.Clear();
        base.Shutdown();
    }

    [SubscribeLocalEvent]
    private void OnArcanaLayerOwnerShutdown(Entity<SpriteComponent> ent, ref ComponentShutdown args)
        => _arcanaLayerOwners.Remove(ent.Owner);

    private void RememberArcanaLayerOwner(EntityUid body, HumanoidVisualLayers layer, ProtoId<MarkingPrototype> id, EntityUid organ)
    {
        if (!DemonLegShape.IsShapeLayer(layer))
            return;

        if (!_arcanaLayerOwners.TryGetValue(body, out var owners))
            _arcanaLayerOwners[body] = owners = new();

        owners[id] = organ;
    }

    private bool MayRemoveArcanaLayer(EntityUid body, HumanoidVisualLayers layer, ProtoId<MarkingPrototype> id, EntityUid old)
    {
        if (!DemonLegShape.IsShapeLayer(layer) || !_arcanaLayerOwners.TryGetValue(body, out var owners)
            || !owners.TryGetValue(id, out var current))
            return true;

        if (current != old)
            return false;

        owners.Remove(id);
        if (owners.Count == 0)
            _arcanaLayerOwners.Remove(body);
        return true;
    }

    protected override void OnArcanaLegAppearanceChanged(EntityUid body)
        => RefreshArcanaLegAppearance(body);

    public void RefreshArcanaLegAppearance(EntityUid body)
    {
        if (TerminatingOrDeleted(body))
            return;

        foreach (var organ in _body.EnumerateOrgans<VisualOrganMarkingsComponent>(body))
        {
            if (!DemonHoofAnatomy.IsNativeShape(organ.Comp2))
                continue;

            RemoveMarkings((organ.Owner, organ.Comp2), body, notify: false);
            ApplyMarkings((organ.Owner, organ.Comp2), body);
        }
    }

    private void ClearPreviousArcanaProjections(Entity<VisualOrganMarkingsComponent> organ, EntityUid current)
    {
        if (organ.Comp.ArcanaAppliedMarkings is not { } previous)
            return;

        // A replicated organ can be added to its new body before the previous body processes removal.
        foreach (var other in previous.Keys.ToArray())
        {
            if (other != current)
                RemoveMarkings(organ, other);
        }
    }

    private static void RememberArcanaProjection(VisualOrganMarkingsComponent organ, EntityUid body, List<Marking> drawn)
    {
        if (DemonHoofAnatomy.IsNativeShape(organ) || organ.ArcanaAppliedMarkings != null)
            (organ.ArcanaAppliedMarkings ??= new())[body] = drawn;
    }

    private static List<Marking> RemoveRenderedMarkings(VisualOrganMarkingsComponent organ, EntityUid body)
    {
        if (organ.ArcanaAppliedMarkings is not { } tracked)
            return organ.AppliedMarkings;

        return tracked.Remove(body, out var drawn) ? drawn : [];
    }

    private ArcanaLegAppearance? ProjectedArcanaLegs(EntityUid body, VisualOrganMarkingsComponent organ)
        => DemonHoofAnatomy.IsNativeShape(organ) && TryComp<HumanoidProfileComponent>(body, out var profile)
           && profile.Species.Id == "Demon" ? GetArcanaLegAppearance(body) : null;

    // A profile-only update may arrive after the raw markings or the body. Do not remove any sprite layers:
    // equipped shoes, their displacement maps, invisibility and unrelated organ markings retain their state.
    private void RefreshProjectedArcanaTint(Entity<VisualOrganComponent> organ, EntityUid body)
    {
        if (!TryComp<VisualOrganMarkingsComponent>(organ.Owner, out var markings) ||
            markings.ShapeLayer is not { } layer ||
            ProjectedArcanaLegs(body, markings) is not { } projection ||
            DemonLegShape.GetShape(layer, projection.Hoofed) is not { } id ||
            markings.Markings.TryGetValue(layer, out var raw) && raw.Any(mark => mark.MarkingId == id) ||
            !_arcanaLayerOwners.TryGetValue(body, out var owners) ||
            !owners.TryGetValue(id, out var owner) || owner != organ.Owner ||
            markings.ArcanaAppliedMarkings is not { } applied || !applied.TryGetValue(body, out var drawn))
            return;

        var index = drawn.FindIndex(mark => mark.MarkingId == id);
        if (index < 0)
            return;

        // Only synthesized forced-color shapes depend on the organ's skin. The physical hoof's palette is its own.
        var proto = ProtoMan.Index(id);
        if (!proto.ForcedColoring)
            return;
        var colors = MarkingColoring.GetMarkingLayerColors(proto, organ.Comp.Profile.SkinColor, organ.Comp.Profile.EyeColor, []);
        if (drawn[index].MarkingColors.SequenceEqual(colors))
            return;

        drawn[index] = new Marking(id, colors);
        for (var i = 0; i < proto.Sprites.Count; i++)
        {
            if (proto.Sprites[i] is SpriteSpecifier.Rsi rsi &&
                _sprite.LayerMapTryGet(body, $"{proto.ID}-{rsi.RsiState}", out var spriteLayer, false))
                _sprite.LayerSetColor(body, spriteLayer, colors[i]);
        }
    }

    private IEnumerable<Marking> ProjectArcanaShape(Entity<VisualOrganMarkingsComponent> organ, ArcanaLegAppearance? projection)
    {
        var markings = AllMarkings(organ);
        if (projection is not { } appearance || organ.Comp.ShapeLayer is not { } layer ||
            DemonLegShape.GetShape(layer, appearance.Hoofed) is not { } id)
            return markings;

        Marking effective;
        var raw = organ.Comp.Markings.GetValueOrDefault(layer);
        var index = raw?.FindIndex(marking => marking.MarkingId == id) ?? -1;
        if (index >= 0)
        {
            if (raw!.Count == 1)
                return markings;
            effective = raw[index];
        }
        else
        {
            var profile = CompOrNull<VisualOrganComponent>(organ.Owner)?.Profile;
            var colors = MarkingColoring.GetMarkingLayerColors(ProtoMan.Index(id), profile?.SkinColor, profile?.EyeColor, []);
            var tint = layer switch
            {
                HumanoidVisualLayers.LFootShape when appearance.Hoofed => appearance.LeftHoof,
                HumanoidVisualLayers.RFootShape when appearance.Hoofed => appearance.RightHoof,
                _ => null,
            };
            if (tint is { } color)
                // Avoid collection expression: List<T> compiles to CollectionsMarshal.SetCount, forbidden in client sandbox.
                colors = new List<Color> { color };

            effective = new Marking(id, colors);
        }
        // Keep the original organ state, including its non-shape markings and removable item.
        return markings.Where(marking => !_marking.TryGetMarking(marking, out var proto) || proto.BodyPart != layer)
            .Append(effective);
    }

    private bool HasArcanaLegPose(EntityUid body, ProtoId<OrganCategoryPrototype> category, HumanoidVisualLayers layer,
        ProtoId<MarkingPrototype> expected)
    {
        if (_body.GetOrgan(body, category) is not { } organ
            || !TryComp<VisualOrganMarkingsComponent>(organ, out var markings))
            return false;

        if (ProjectedArcanaLegs(body, markings) is { } appearance)
            return DemonLegShape.GetShape(layer, appearance.Hoofed) == expected;

        return markings.Markings.TryGetValue(layer, out var shapes) && shapes.Any(shape => shape.MarkingId == expected);
    }
}

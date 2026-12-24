using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    public ArcanaLegAppearance? GetArcanaLegAppearance(EntityUid body)
        => CompOrNull<VisualBodyComponent>(body)?.ArcanaLegs;

    /// <summary>
    /// Apply a remote recipient's appearance only to a client-owned preview doll.
    /// </summary>
    public void ApplyArcanaPreviewLegs(EntityUid doll, ArcanaLegAppearance? appearance)
    {
        if (IsClientSide(doll) && TryComp<VisualBodyComponent>(doll, out var visual) &&
            TryComp<HumanoidProfileComponent>(doll, out var profile) && profile.Species.Id == "Demon")
            SetArcanaLegAppearance((doll, visual), appearance);
    }

    private void SetArcanaLegAppearance(Entity<VisualBodyComponent> body, ArcanaLegAppearance? value)
    {
        if (body.Comp.ArcanaLegs == value)
            return;

        body.Comp.ArcanaLegs = value;
        Dirty(body);
        OnArcanaLegAppearanceChanged(body.Owner);
    }

    private void ApplyArcanaLegAppearance(Entity<VisualBodyComponent> body, HumanoidCharacterAppearance appearance, bool isArcana)
        => SetArcanaLegAppearance(body, GetArcanaLegAppearance(appearance, isArcana));

    private static ArcanaLegAppearance? GetArcanaLegAppearance(HumanoidCharacterAppearance appearance, bool isArcana)
    {
        return isArcana ? new ArcanaLegAppearance(
            DemonLegShape.IsHoofed(appearance.Markings),
            ColorOf("FootLeft", HumanoidVisualLayers.LFootShape),
            ColorOf("FootRight", HumanoidVisualLayers.RFootShape)) : null;

        Color? ColorOf(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer)
        {
            if (!appearance.Markings.TryGetValue(organ, out var layers)
                || !layers.TryGetValue(layer, out var candidates))
                return null;

            var expected = DemonLegShape.GetShape(layer, true);
            foreach (var shape in candidates)
            {
                if (shape.MarkingId == expected && shape.MarkingColors is { Count: > 0 })
                    return shape.MarkingColors[0];
            }
            return null;
        }
    }

    protected virtual void OnArcanaLegAppearanceChanged(EntityUid body) { }

    private void CopyArcanaLegAppearance(EntityUid source, EntityUid target)
    {
        if (GetArcanaLegAppearance(source) is { } appearance
            && TryComp<VisualBodyComponent>(target, out var visual)
            && TryComp<HumanoidProfileComponent>(target, out var profile)
            && profile.Species.Id == "Demon")
            SetArcanaLegAppearance((target, visual), appearance);
    }

    public void CaptureArcanaLegAppearance(EntityUid body, HumanoidCharacterAppearance appearance)
    {
        if (GetArcanaLegAppearance(body) is not { } native)
            return;

        // The appearance snapshot is editable; never alias graft markings when adapting it.
        foreach (var (organ, layers) in appearance.Markings.ToArray())
            appearance.Markings[organ] = new(layers);
        DemonLegShape.Apply(appearance.Markings, appearance.SkinColor, appearance.EyeColor, ProtoMan, native.Hoofed);
        if (!native.Hoofed)
            return;

        SetFallback("FootLeft", HumanoidVisualLayers.LFootShape, native.LeftHoof);
        SetFallback("FootRight", HumanoidVisualLayers.RFootShape, native.RightHoof);
        return;

        void SetFallback(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer, Color? tint)
        {
            if (tint is not { } color || _tailBody.GetOrgan(body, organ) is { } uid
                && TryComp<VisualOrganMarkingsComponent>(uid, out var markings)
                && markings.Markings.TryGetValue(layer, out var shapes)
                && shapes.Any(shape => shape.MarkingId == DemonLegShape.GetShape(layer, true)))
                return;

            var current = appearance.Markings[organ][layer][0];
            // Avoid collection expression: List<T> compiles to CollectionsMarshal.SetCount, forbidden in client sandbox.
            appearance.Markings[organ][layer] = new List<Marking> { current.WithColor(color) };
        }
    }
}

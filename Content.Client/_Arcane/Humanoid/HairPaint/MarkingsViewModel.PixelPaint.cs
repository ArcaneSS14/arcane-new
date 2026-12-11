using Content.Client._Arcane.Humanoid.HairPaint;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

public sealed partial class MarkingsViewModel
{
    internal Func<HumanoidCharacterProfile?>? PixelPaintProfile { get; set; }
    private HairPaintWindow? _pixelPaintWindow;

    internal void OpenPixelPaint(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer,
        Marking marking, HairPaintSource source)
    {
        if (PixelPaintProfile?.Invoke() is not { } profile || !MarkingPixelPaint.Supports(layer))
            return;

        ClosePixelPaint();

        HumanoidCharacterProfile? Preview(string? paint)
        {
            var markings = GetPreviewMarkings();
            if (!TryFind(markings, out var current, out var index))
                return null;

            current[index] = current[index] with { PixelPaint = paint };
            return profile.WithCharacterAppearance(profile.Appearance.WithMarkings(markings));
        }

        void Apply(string? paint)
        {
            // The profile/slot and original selected marking must still be the same.
            if (!ReferenceEquals(profile, PixelPaintProfile?.Invoke())
                || !TryFind(_markings, out var current, out var index)
                || !marking.Equals(current[index])
                || string.Equals(marking.PixelPaint, paint, StringComparison.Ordinal))
                return;

            current[index] = current[index] with { PixelPaint = paint };
            MarkingsChanged?.Invoke(organ, layer);
        }

        bool TryFind(Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> sourceMarkings,
            out List<Marking> current, out int index)
        {
            current = null!;
            index = -1;
            return sourceMarkings.TryGetValue(organ, out var layers) && layers.TryGetValue(layer, out current!)
                && (index = current.FindIndex(entry => entry.MarkingId == marking.MarkingId)) >= 0;
        }

        var budget = MarkingPixelPaint.MaxProfilePixels;
        foreach (var (otherOrgan, otherLayers) in _markings)
        foreach (var (otherLayer, otherMarkings) in otherLayers)
        foreach (var other in otherMarkings)
        {
            if (otherOrgan == organ && otherLayer == layer && other.MarkingId == marking.MarkingId)
                continue;

            if (other.PixelPaint is { } paint && MarkingPixelPaint.TryDecode(paint, out var otherColors))
                budget -= otherColors.Count;
        }

        var window = new HairPaintWindow(source, marking, layer == HumanoidVisualLayers.FacialHair, budget, Preview, Apply);
        _pixelPaintWindow = window;
        void CloseOnChange(ProtoId<OrganCategoryPrototype> _, HumanoidVisualLayers __) => ClosePixelPaint();
        window.OnClose += () =>
        {
            MarkingsReset -= ClosePixelPaint;
            MarkingsChanged -= CloseOnChange;
            if (_pixelPaintWindow == window)
                _pixelPaintWindow = null;
        };
        MarkingsReset += ClosePixelPaint;
        MarkingsChanged += CloseOnChange;
        window.OpenCentered();
    }

    internal void ClosePixelPaint() => _pixelPaintWindow?.Close();
}

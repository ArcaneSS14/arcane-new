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
    internal Func<int?>? PixelPaintSlot { get; set; }
    private HairPaintWindow? _pixelPaintWindow;

    internal void OpenPixelPaint(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer,
        Marking marking, HairPaintSource source)
    {
        if (PixelPaintProfile?.Invoke() is null || !MarkingPixelPaint.Supports(layer))
            return;

        ClosePixelPaint();
        var slot = PixelPaintSlot?.Invoke();

        HumanoidCharacterProfile? Preview(string? paint)
        {
            var markings = GetPreviewMarkings();
            if (!TryFind(markings, out var current, out var index))
                return null;

            current[index] = current[index] with { PixelPaint = paint };
            var currentProfile = PixelPaintProfile?.Invoke();
            return currentProfile?.WithCharacterAppearance(currentProfile.Appearance.WithMarkings(markings));
        }

        bool Apply(string? paint)
        {
            // Unrelated profile edits can replace the profile object without changing the slot.
            if (PixelPaintProfile?.Invoke() is null || PixelPaintSlot?.Invoke() != slot
                || !TryFind(_markings, out var current, out var index)
                || !marking.Equals(current[index]))
                return false;

            if (string.Equals(marking.PixelPaint, paint, StringComparison.Ordinal))
                return true;

            if (!MarkingPixelPaint.TryDecode(paint, out var pixels) || pixels.Count > GetBudget())
                return false;

            current[index] = current[index] with { PixelPaint = paint };
            MarkingsChanged?.Invoke(organ, layer);
            return true;
        }

        bool TryFind(Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> sourceMarkings,
            out List<Marking> current, out int index)
        {
            current = null!;
            index = -1;
            return sourceMarkings.TryGetValue(organ, out var layers) && layers.TryGetValue(layer, out current!)
                && (index = current.FindIndex(entry => entry.MarkingId == marking.MarkingId)) >= 0;
        }

        int GetBudget()
        {
            var remaining = MarkingPixelPaint.MaxProfilePixels;
            foreach (var (otherOrgan, otherLayers) in _markings)
            foreach (var (otherLayer, otherMarkings) in otherLayers)
            foreach (var other in otherMarkings)
            {
                if (otherOrgan == organ && otherLayer == layer && other.MarkingId == marking.MarkingId)
                    continue;

                if (other.PixelPaint is { } paint && MarkingPixelPaint.TryDecode(paint, out var otherColors))
                    remaining -= otherColors.Count;
            }
            return remaining;
        }

        var window = new HairPaintWindow(source, marking, layer == HumanoidVisualLayers.FacialHair, GetBudget(), Preview, Apply);
        _pixelPaintWindow = window;
        window.OnClose += () =>
        {
            if (_pixelPaintWindow == window)
                _pixelPaintWindow = null;
        };
        window.OpenCentered();
    }

    internal void ClosePixelPaint() => _pixelPaintWindow?.Close();
}

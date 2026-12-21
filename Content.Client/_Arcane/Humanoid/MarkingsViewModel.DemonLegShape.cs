using Content.Shared.Humanoid;

namespace Content.Client.Humanoid;

public sealed partial class MarkingsViewModel
{
    internal bool PairDemonLegs { get; set; }

    internal void SetDemonLegShape(HumanoidCharacterAppearance appearance, bool hoofed)
    {
        // Notify the editor once, after all four layers agree. Leave unrelated markings untouched.
        DemonLegShape.Apply(Markings, appearance.SkinColor, appearance.EyeColor, _prototype, hoofed);
        MarkingsReset?.Invoke();
    }
}

using Content.Shared.Humanoid;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    private void InitializeInitial()
    {
        SubscribeLocalEvent<VisualBodyComponent, MapInitEvent>(OnVisualMapInit, after: [typeof(InitialBodySystem)]);
        InitializeOptionalHumanTail(); // Arcane
    }

    private void OnVisualMapInit(Entity<VisualBodyComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<HumanoidProfileComponent>(ent, out var humanoidProfile))
            return;

        // Arcane-Start: Initialize the native leg shape before applying the default organ visuals.
        var appearance = HumanoidCharacterAppearance.DefaultWithSpecies(humanoidProfile.Species, humanoidProfile.Sex);
        if (humanoidProfile.Species.Id == "Demon")
            ApplyArcanaLegAppearance(ent, appearance, true);
        // Arcane-End
        ApplyAppearanceTo(ent.AsNullable(), appearance, humanoidProfile.Sex); // Arcane-Edit: inline species defaults > prepared appearance
    }
}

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

        // Arcane-Edit-Start: Preserve the selected legs independently of the attached organs.
        var appearance = HumanoidCharacterAppearance.DefaultWithSpecies(humanoidProfile.Species, humanoidProfile.Sex);
        if (humanoidProfile.Species.Id == "Demon")
            ApplyArcanaLegAppearance(ent, appearance, true);
        ApplyAppearanceTo(ent.AsNullable(), appearance, humanoidProfile.Sex);
        // Arcane-Edit-End
    }
}

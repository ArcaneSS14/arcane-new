using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Body;

public sealed partial class VisualBodyComponent
{
    /// <summary>
    /// The owner's selected appearance, independent of the shapes of grafted limbs.
    /// Derived from the profile and replicated; not map data.
    /// </summary>
    [AutoNetworkedField]
    public ArcanaLegAppearance? ArcanaLegs;
}

[Serializable, NetSerializable]
public readonly record struct ArcanaLegAppearance(bool Hoofed, Color? LeftHoof, Color? RightHoof);

// Client rendering bookkeeping is separate from networked/raw donor markings.
public sealed partial class VisualOrganMarkingsComponent
{
    [ViewVariables]
    public Dictionary<EntityUid, List<Marking>>? ArcanaAppliedMarkings;
}

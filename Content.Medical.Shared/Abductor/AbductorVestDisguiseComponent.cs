// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;

namespace Content.Medical.Shared.Abductor;

[RegisterComponent]
public sealed partial class AbductorVestDisguiseComponent : Component;

[RegisterComponent]
public sealed partial class AbductorDisguiseStateComponent : Component
{
    [DataField]
    public EntityUid? RevertAction;

    [DataField]
    public string? OriginalName;

    [DataField]
    public Dictionary<EntityUid, DisguiseData>? OriginalOrganData;

    // Arcane-Start
    /// <summary>
    /// Organ UIDs captured when the disguise was first applied, including organs without a matching disguise layer.
    /// Organs attached later are excluded so restoring the disguise leaves them intact.
    /// </summary>
    [DataField]
    public HashSet<EntityUid>? OriginalOrgans;

    /// <summary>
    /// The body's leg appearance before the first disguise, independent of actual organ markings.
    /// </summary>
    public ArcanaLegAppearance? OriginalArcanaLegs;
    // Arcane-End

    [DataField]
    public HumanoidCharacterProfile? OriginalProfile;
}

public sealed partial class DisguiseRevertEvent : InstantActionEvent
{
    [DataField]
    public bool RaiseRenameEvents;
}

[Serializable, NetSerializable, DataRecord]
public partial record struct DisguiseData(
    PrototypeLayerData PrototypeLayerData,
    Dictionary<Sex, string>? SexStateOverrides,
    OrganMarkingData MarkingData,
    HumanoidVisualLayers? ShapeLayer, // Arcane
    HashSet<Enum> HideableLayers,
    Dictionary<Enum, HashSet<Enum>> DependentHidingLayers);

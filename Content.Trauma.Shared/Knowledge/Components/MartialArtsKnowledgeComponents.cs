// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Shared.MartialArts.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MartialArtsKnowledgeComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Blocked;

    /// <summary>
    /// Set to false to disable gaining XP by performing combos.
    /// </summary>
    [DataField]
    public bool GiveExperience = true;

    [DataField, AutoNetworkedField]
    public int TemporaryBlockedCounter;

    [DataField(required: true)]
    public SpriteSpecifier Icon;

    // Arcane-Start
    /// <summary>
    /// Formal learning unlocks this art permanently; proficiency gained through practice does not.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PermanentAccess;

    /// <summary>
    /// Availability provided by currently applied equipment grants.
    /// </summary>
    [AutoNetworkedField]
    public bool EquipmentAccess;

    /// <summary>
    /// Availability provided by currently active physical skill chips.
    /// </summary>
    [AutoNetworkedField]
    public bool ChipAccess;

    /// <summary>
    /// Server-side source identity and exact signed level contribution, not copied with learned knowledge.
    /// </summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, int> EquipmentSources = new();
    // Arcane-End
}

// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Knowledge.Prototypes;

namespace Content.Trauma.Common.Knowledge.Components;

/// <summary>
/// Stores information about a set of knowledge units, assigned
/// to a dummy entity that is parented to some entity with <see cref="KnowledgeContainerComponent"/>, usually a brain.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, EntityCategory("Knowledge")]
public sealed partial class KnowledgeComponent : Component
{
    /// <summary>
    /// Category of that knowledge.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<KnowledgeCategoryPrototype> Category;

    /// <summary>
    /// Current learned level of this knowledge. <!-- Arcane-Edit: 0-100 > bounded by the knowledge type -->
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public int LearnedLevel;

    /// <summary>
    /// Current Stored experience.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Experience;

    /// <summary>
    /// Experience required for the next learned level. <!-- Arcane-Edit: cost for one roll > next learned level -->
    /// </summary>
    // Arcane-Edit-Start
    public int ExperienceCost => LearnedLevel >= MaxLevel ? 0 : SkillProgression.Threshold(LearnedLevel);
    // Arcane-Edit-End

    [DataField] public int MaxLevel = SkillProgression.MaxSkillLevel; // Arcane

    /// <summary>
    /// If true, this knowledge will become permanent, unless a system removes them forcefully.
    /// Used only for debug or admin abuse.
    /// </summary>
    [DataField]
    public bool Unremoveable;

    /// <summary>
    /// If true, the knowledge won't get displayed in the Memory tab of the character menu.
    /// </summary>
    [DataField]
    public bool Hidden;

    /// <summary>
    /// Color of the sidebar in the character UI.
    /// </summary>
    [DataField]
    public Color Color = Color.White;

    /// <summary>
    /// Sprite to display in the character UI.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Sprite;

    /// <summary>
    /// Temporary levels that are granted by certain equipment and skillchips.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int TemporaryLevel;

    /// <summary>
    /// The effective learned and bonus levels. <!-- Arcane-Edit: learned + temporary > learned plus all bonuses -->
    /// </summary>
    [ViewVariables]
    public int NetLevel => BorgLevel ?? Math.Clamp(LearnedLevel + TemporaryLevel + RoleLevel + AntagLevel + EquipmentLevel, 0, MaxLevel); // Arcane-Edit: 0..100 with temporary > per-type cap with separate bonuses

    // Arcane-Start
    [AutoNetworkedField] public int RoleLevel;
    [AutoNetworkedField] public int AntagLevel;
    [AutoNetworkedField] public int EquipmentLevel;
    [AutoNetworkedField] public int? BorgLevel;
    public bool BonusOnly;
    // Arcane-End

    /// <summary>
    /// Temporary experience boosts that are granted by certain equipment.
    /// </summary>
    [DataField]
    public int BonusExperience;

    /// <summary>
    /// Stores the next time this component will allow gaining XP.
    /// </summary>
    [DataField]
    public TimeSpan TimeToNextExperience = TimeSpan.Zero;

    /// <summary>
    /// Stores what should be used to calculate the next xp timestamp.
    /// </summary>
    [DataField]
    public TimeSpan TimeBetweenExperience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Array of point costs for each mastery level, including 0.
    /// The number of entries controls the highest level available to select. <!-- Arcane-Edit: default five mastery tiers > available level choices -->
    /// If this is null, you can't opt in to this knowledge.
    /// </summary>
    [DataField(required: true)]
    public int[]? Costs = null;

    /// <summary>
    /// Determines if the skill can be learned by doing or if it needs formal training.
    /// </summary>
    [DataField]
    public bool Complex = false;
}

// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Common.Knowledge;

/// <summary>
/// Stores changes to skill masteries for either a species or character.
/// For a species it is used inside <see cref="KnowledgeProfilePrototype"/> and is absolute.
/// For a character it is relative to the species.
/// </summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct KnowledgeProfile
{
    /// <summary>
    /// Each skill and the mastery level from [0, Costs.Length] (usually 5)
    /// </summary>
    public Dictionary<EntProtoId, int> Mastery;

    public KnowledgeProfile(Dictionary<EntProtoId, int> mastery)
    {
        Mastery = mastery;
    }

    /// <summary>
    /// Create an empty profile which uses the parent as-is.
    /// </summary>
    public KnowledgeProfile()
        : this(new Dictionary<EntProtoId, int>())
    {
    }

    /// <summary>
    /// Make a deep copy of another profile
    /// </summary>
    public KnowledgeProfile(KnowledgeProfile other)
        : this(new Dictionary<EntProtoId, int>(other.Mastery))
    {
    }

    /// <summary>
    /// Verify potentially outdated/untrusted profile data.
    /// </summary>
    // Arcane-Edit-Start: Discard retired choices and reset only the skills if the remaining selection is invalid.
    public static KnowledgeProfile Verify(Dictionary<string, int> mastery, IPrototypeManager proto, int pointsLimit)
    {
        var profile = new KnowledgeProfile();
        foreach (var (id, level) in mastery)
            profile.Mastery.Add(id, level);

        var factory = IoCManager.Resolve<IComponentFactory>();
        return profile.Sanitize(pointsLimit,
            id => proto.TryIndex(id, out var entity) &&
                  entity.TryComp<Components.KnowledgeComponent>(out var knowledge, factory)
                ? knowledge.Costs
                : null);
    }

    public KnowledgeProfile Sanitize(int pointsLimit, Func<EntProtoId, int[]?> costsFor)
    {
        var valid = new KnowledgeProfile();
        foreach (var (id, level) in Mastery)
        {
            if (costsFor(id) is not { } costs)
                continue;

            if ((uint) level > SkillProgression.MaxSkillLevel || level >= costs.Length)
                return new KnowledgeProfile();

            var cost = costs[level];
            if (cost > pointsLimit)
                return new KnowledgeProfile();

            pointsLimit -= cost;
            valid.Mastery.Add(id, level);
        }

        return valid;
    }
    // Arcane-Edit-End

    public bool MemberwiseEquals(KnowledgeProfile other)
    {
        if (Mastery.Count != other.Mastery.Count)
            return false;

        foreach (var (id, change) in Mastery)
        {
            if (!other.Mastery.TryGetValue(id, out var otherChange) || otherChange != change)
                return false;
        }

        return true;
    }
}

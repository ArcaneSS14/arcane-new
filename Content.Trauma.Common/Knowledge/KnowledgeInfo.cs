// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Common.Knowledge;

[Serializable, NetSerializable]
// Arcane-Edit-Start: The read-only UI payload includes the effective-level breakdown.
public record struct KnowledgeInfo(string Name, string Desc, Color Color, SpriteSpecifier? Sprite,
    int LearnedLevel, int NetLevel, int CurrentExp, int ExpCost, string Id)
{
    public int RoleLevel;
    public int AntagLevel;
    public int ChipLevel;
    public int EquipmentLevel;
    public int MaxLevel;
}
// Arcane-Edit-End

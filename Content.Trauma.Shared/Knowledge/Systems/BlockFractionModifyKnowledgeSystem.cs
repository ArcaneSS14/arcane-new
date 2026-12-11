// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class BlockFractionModifyKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<KnowledgeHolderComponent, GetBlockFractionEvent>(OnShieldSkill); // Arcane-Edit: apply only with an existing skill unit > apply from level zero
    }

    // Arcane-Start
    private static readonly EntProtoId Shield = "KnowledgeWeaponsShield";

    private void OnShieldSkill(Entity<KnowledgeHolderComponent> ent, ref GetBlockFractionEvent args)
    {
        if (_knowledge.SkillsEnabled && _knowledge.GetContainer(ent) is { } brain)
            args.Fraction *= SkillProgression.Effect(_knowledge.GetKnowledge(brain, Shield)?.Comp.NetLevel ?? 0);
        _knowledge.RelayActiveEvent(ent, ref args);
    }
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnBlockFractionModify(Entity<BlockFractionKnowledgeComponent> ent, ref GetBlockFractionEvent args)
    {
        var level = _knowledge.GetLevel(ent.Owner);
        args.Fraction *= ent.Comp.Curve.GetCurve(level);
    }
}

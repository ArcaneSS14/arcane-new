// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Chemistry;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge; // Arcane
using Content.Trauma.Shared.Knowledge.Components;

namespace Content.Trauma.Shared.Knowledge.Systems;

/// <summary>
/// Handles first aid knowledge interactions.
/// </summary>
public sealed partial class FirstAidKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<KnowledgeHolderComponent, UserModifyInjectTimeEvent>(OnFirstAidSkill); // Arcane-Edit: unit-only > apply from level zero
        SubscribeLocalEvent<InjectTimeKnowledgeComponent, UserModifyInjectTimeEvent>(OnModifyInjectTime);
    }

    // Arcane-Start
    private static readonly EntProtoId FirstAid = "FirstAidKnowledge";

    private void OnFirstAidSkill(Entity<KnowledgeHolderComponent> ent, ref UserModifyInjectTimeEvent args)
    {
        if (_knowledge.SkillsEnabled && _knowledge.GetContainer(ent) is { } brain)
            args.Delay *= SkillProgression.Delay(_knowledge.GetKnowledge(brain, FirstAid)?.Comp.NetLevel ?? 0);
        _knowledge.RelayEvent(ent, ref args);
    }
    // Arcane-End

    private void OnModifyInjectTime(Entity<InjectTimeKnowledgeComponent> ent, ref UserModifyInjectTimeEvent args)
    {
        var level = _knowledge.GetLevel(ent.Owner);
        if (args.Delay > TimeSpan.Zero)
            args.Delay *= ent.Comp.Curve.GetCurve(level);
    }
}

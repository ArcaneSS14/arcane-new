using System.Linq;
using Content.Medical.Shared.Surgery.Tools;
using Content.Shared.Construction;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;

namespace Content.Arcane.Shared.Construction;

public sealed partial class EngineeringToolSkillSystem : EntitySystem
{
    [Dependency] private CommonKnowledgeSystem _knowledge = default!;

    private static readonly HashSet<ProtoId<ToolQualityPrototype>> EngineeringQualities =
        ["Welding", "Anchoring", "Screwing", "Prying", "Cutting", "Pulsing"];

    [SubscribeLocalEvent]
    private void OnToolDelay(Entity<KnowledgeHolderComponent> ent, ref EngineeringToolDelayEvent args)
    {
        if (!args.Qualities.Any(EngineeringQualities.Contains) ||
            (HasComp<SurgeryToolComponent>(args.Tool) && !HasComp<DualUseEngineeringToolComponent>(args.Tool)))
            return;

        args.Multiplier *= MinimumConstructionSkill.EngineeringDelay(_knowledge, ent);
    }
}

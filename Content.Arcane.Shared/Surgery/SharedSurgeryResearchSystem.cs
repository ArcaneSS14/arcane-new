using System.Linq;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Surgery;

/// <summary>
/// Gates surgeries on the research of the surgeon's own network, wherever the surgeon and the patient are.
/// </summary>
public abstract partial class SharedSurgeryResearchSystem : EntitySystem
{
    // The shared choices list has no surgeon, so research is checked when a surgeon looks at it or operates.
    [SubscribeLocalEvent]
    private void OnTechnologyValid(Entity<SurgeryTechnologyConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (args.Cancelled)
            return;

        if (!IsResearchedFor((ent, ent.Comp), args.User))
            args.Cancelled = true;
    }

    /// <summary>
    /// Whether the surgeon's research network allows the surgery; surgeries without a technology condition always do.
    /// </summary>
    public bool IsResearchedFor(Entity<SurgeryTechnologyConditionComponent?> surgery, EntityUid user)
    {
        if (!Resolve(surgery, ref surgery.Comp, false))
            return true;

        var researched = GetResearchedTechnologies(user);
        var replaced = surgery.Comp.ReplacedBy is { } replacement && researched.Contains(replacement);
        return !replaced && researched.Contains(surgery.Comp.Technology) != surgery.Comp.Inverse;
    }

    protected abstract IReadOnlyCollection<ProtoId<TechnologyPrototype>> GetResearchedTechnologies(EntityUid user);
}

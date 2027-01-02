using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Shared.Objectives.Components;
using Content.Shared.Roles;

namespace Content.Arcane.Server.CorticalBorer.Objectives;

public sealed partial class CorticalBorerWillingHostsConditionSystem : EntitySystem
{
    [Dependency] private SharedRoleSystem _roles = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CorticalBorerWillingHostsConditionComponent, ObjectiveGetProgressEvent>(OnGetProgress);
    }

    private void OnGetProgress(Entity<CorticalBorerWillingHostsConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        if (ent.Comp.Target <= 0 ||
            !_roles.MindHasRole<CorticalBorerRoleComponent>((args.MindId, args.Mind), out var role))
        {
            args.Progress = 0f;
            return;
        }

        args.Progress = MathF.Min(1f, role.Value.Comp2.WillingHosts.Count / (float) ent.Comp.Target);
    }
}

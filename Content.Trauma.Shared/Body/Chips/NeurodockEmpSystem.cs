using Content.Shared.Body;
using Content.Shared.Emp;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.Body.Chips;

public sealed partial class NeurodockEmpSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    public override void Initialize()
    {
        if (_net.IsServer)
        {
            SubscribeLocalEvent<EmpDisabledComponent, ComponentStartup>(OnDisabled);
            SubscribeLocalEvent<EmpDisabledComponent, ComponentShutdown>(OnEnabled);
        }
    }

    [SubscribeLocalEvent]
    private void OnPulse(Entity<NeurodockEmpSensitiveComponent> ent, ref EmpPulseEvent args)
    {
        if (_body.GetBody(ent.Owner) == null)
            return;

        args.Affected = true;
        args.Disabled = true;
    }

    private void OnDisabled(Entity<EmpDisabledComponent> ent, ref ComponentStartup args)
        => Refresh(ent);

    private void OnEnabled(Entity<EmpDisabledComponent> ent, ref ComponentShutdown args)
        => Refresh(ent);

    private void Refresh(EntityUid dock)
    {
        if (HasComp<NeurodockEmpSensitiveComponent>(dock) && _body.GetBody(dock) is { } body)
            _knowledge.RecomputeChipModifiers(body);
    }
}

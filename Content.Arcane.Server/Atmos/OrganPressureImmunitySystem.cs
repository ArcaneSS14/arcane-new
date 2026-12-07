using Content.Arcane.Shared.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;

namespace Content.Arcane.Server.Atmos;

public sealed partial class OrganPressureImmunitySystem : EntitySystem
{
    [Dependency] private BarotraumaSystem _barotrauma = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<OrganPressureImmunityComponent, RefreshPressureImmunityEvent>(OnRefresh);
        SubscribeLocalEvent<OrganPressureImmunityComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<OrganPressureImmunityComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnRefresh(Entity<OrganPressureImmunityComponent> ent, ref RefreshPressureImmunityEvent args)
    {
        if (ent.Comp.Running)
            args.IsImmune = true;
    }

    private void OnStartup(Entity<OrganPressureImmunityComponent> ent, ref ComponentStartup args)
        => _barotrauma.RefreshPressureImmunity(ent);

    private void OnShutdown(Entity<OrganPressureImmunityComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            _barotrauma.RefreshPressureImmunity(ent);
    }
}

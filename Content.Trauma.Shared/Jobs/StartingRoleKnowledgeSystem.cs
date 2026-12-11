using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.Jobs;

public sealed partial class StartingRoleKnowledgeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private OrganChipSystem _chips = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<StartingRoleKnowledgeComponent, MapInitEvent>(OnSpawn,
            after: [typeof(InitialBodySystem), typeof(LoadoutSystem)]);
    }

    private void OnSpawn(Entity<StartingRoleKnowledgeComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || _knowledge.GetContainer(ent) == null)
            return;

        if (ent.Comp.Neurodock is { } startingDock)
            _chips.SetStartingNeurodock(ent, startingDock);

        if (ent.Comp.Job is { } jobId && ProtoMan.TryIndex(jobId, out var job))
        {
            foreach (var special in job.Special)
            {
                if (special is RoleKnowledgeSpecial role)
                {
                    if (role.Neurodock is { } dock)
                        _chips.SetStartingNeurodock(ent, dock);
                    _knowledge.SetRoleBonuses(ent, ent.Comp.Skills ?? role.Skills, role.ChipPenaltyImmunity);
                }
                else if (special is OrganChipsSpecial loadout)
                    InstallMissing(ent, loadout.Chips);
            }
        }

        InstallMissing(ent, ent.Comp.Chips);
        RemCompDeferred(ent, ent.Comp);
    }

    private void InstallMissing(EntityUid body, IEnumerable<EntProtoId<OrganChipComponent>> loadout)
    {
        var existing = new HashSet<string>();
        foreach (var organ in _body.EnumerateOrgans<OrganChipContainerComponent>(body))
        {
            foreach (var chip in organ.Comp2.Container.ContainedEntities)
            {
                if (Prototype(chip) is { } proto)
                    existing.Add(proto.ID);
            }
        }

        foreach (var chip in loadout)
        {
            if (existing.Add(chip.Id))
                _chips.InstallChip(body, chip);
        }
    }
}

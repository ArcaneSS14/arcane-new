using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Trauma.Common.Roles;
using Content.Trauma.Common.Wizard;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.Jobs;

public sealed partial class AntagSkillLoadoutSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private OrganChipSystem _chips = default!;

    [SubscribeLocalEvent]
    private void OnRoleAdded(Entity<AntagSkillLoadoutComponent> ent, ref RoleGotAddedEvent args)
    {
        if (_net.IsServer && args.Mob is { } body)
            Apply(body, ent.Comp);
    }

    [SubscribeLocalEvent]
    private void OnRoleRemoved(Entity<AntagSkillLoadoutComponent> ent, ref RoleGotRemovedEvent args)
    {
        if (!_net.IsServer || args.Mob is not { } body || !TryComp<MindComponent>(args.Mind, out var mind))
            return;

        Refresh(body, mind, ent.Owner, clearWhenAbsent: true);
    }

    [SubscribeLocalEvent]
    private void OnMindAdded(Entity<AntagSkillLoadoutComponent> ent, ref RoleMindAddedEvent args)
    {
        if (_net.IsServer && !HasComp<MindSwappingComponent>(args.Mob) &&
            TryComp<MindComponent>(args.Mind, out var mind))
            Refresh(args.Mob, mind, excluded: null, clearWhenAbsent: false);
    }

    private void Refresh(EntityUid body, MindComponent mind, EntityUid? excluded, bool clearWhenAbsent)
    {
        var roles = mind.MindRoleContainer.ContainedEntities;
        for (var i = roles.Count - 1; i >= 0; i--)
        {
            if (roles[i] == excluded || !TryComp<AntagSkillLoadoutComponent>(roles[i], out var loadout))
                continue;

            Apply(body, loadout);
            return;
        }

        if (clearWhenAbsent)
            _knowledge.SetAntagBonuses(body, new Dictionary<EntProtoId, int>());
    }

    private void Apply(EntityUid body, AntagSkillLoadoutComponent loadout)
    {
        if (_knowledge.GetContainer(body) is not { } brain)
            return;

        _knowledge.SetAntagBonuses(body, loadout.Bonuses);
        if (loadout.RoleBonuses is { } role)
            _knowledge.SetRoleBonuses(body, role, loadout.ChipPenaltyImmunity);

        if (loadout.AppliedStartingChips)
            return;

        if (loadout.Neurodock is { } dock)
            _chips.SetStartingNeurodock(body, dock);

        loadout.AppliedStartingChips = true;
        foreach (var chip in loadout.Chips)
            _chips.InstallChip(body, chip);
    }
}

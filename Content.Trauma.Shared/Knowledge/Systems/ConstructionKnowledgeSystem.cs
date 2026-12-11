// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Factory.Common.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Popups;
using Content.Trauma.Common.Construction;
using Content.Trauma.Common.Knowledge.Components;
/* // Arcane-Edit-Start
using Content.Trauma.Common.Quality;
*/ // Arcane-Edit-End
using Content.Trauma.Shared.Forging;
using Content.Shared.Construction; // Arcane
/* // Arcane-Edit-Start
using Content.Trauma.Shared.Knowledge.Quality;
*/ // Arcane-Edit-End

namespace Content.Trauma.Shared.Knowledge.Systems;

/// <summary>
/// Controls construction knowledge requirements.
/// </summary>
public sealed partial class ConstructionKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    // Arcane-Start
    private const int ConstructionExperience = 5;
    private const int ForgingExperience = 10;
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnConstructAttempt(Entity<KnowledgeHolderComponent> ent, ref ConstructAttemptEvent args)
    {
        if (args.Cancelled || !_knowledge.SkillsEnabled || !ProtoMan.Resolve<ConstructionPrototype>(args.Prototype, out var proto))
            return;

        if (_knowledge.GetContainer(ent) is not { } brain)
        {
            if (args.LogError)
                _popup.PopupEntity("You have no brain!", ent, ent, PopupType.MediumCaution);
            args.Cancelled = true;
            return;
        }

        // require theory knowledge mastery, you can't make something if you cant even understand what it is
        // practical knowledge just controls how easy it is to mess up
        foreach (var (id, mastery) in proto.Theory)
        {
            if (!brain.Comp.KnowledgeDict.TryGetValue(id, out var unit) || _knowledge.GetMastery(unit) < mastery)
            {
                if (args.LogError)
                {
                    var masteryName = _knowledge.GetMasteryString(mastery);
                    var name = ProtoMan.Index(id).Name;
                    _popup.PopupEntity($"You are missing {masteryName} {name} to construct that!", ent, ent, PopupType.MediumCaution);
                }
                args.Cancelled = true;
                return;
            }
        }
    }

    // Arcane-Edit-Start: Practice replaces quality rolls; construction and forging use Engineering.
    [SubscribeLocalEvent]
    private void OnConstructed(Entity<KnowledgeHolderComponent> ent, ref ConstructedEvent args)
        => AddEngineeringExperience(ent, ConstructionExperience);

    [SubscribeLocalEvent]
    private void OnConstructionStep(Entity<KnowledgeHolderComponent> ent, ref ConstructionStepPracticedEvent args)
        => AddEngineeringExperience(ent, ConstructionExperience);

    [SubscribeLocalEvent]
    private void OnForgingCompleted(Entity<KnowledgeHolderComponent> ent, ref ForgingCompletedEvent args)
        => AddEngineeringExperience(ent, ForgingExperience);

    private void AddEngineeringExperience(EntityUid user, int experience)
    {
        if (_knowledge.GetContainer(user) is { } brain)
            _knowledge.AddExperience(brain, MinimumConstructionSkill.Engineering, experience);
    }
    // Arcane-Edit-End
}

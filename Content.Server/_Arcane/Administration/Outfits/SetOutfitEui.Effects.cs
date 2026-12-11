using System;
using System.Linq;
using Content.Server.Jobs;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Database;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    private HashSet<OutfitJobEffect>? _availableJobEffects;

    private void OnEditorPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<JobPrototype>() && !args.WasModified<EntityPrototype>())
            return;

        var previous = _availableJobEffects;
        _availableJobEffects = null;
        if (!IsShutDown && previous != null && !previous.SetEquals(GetAvailableJobEffects()))
            StateDirty();
    }

    private void QueueCloseMissingTarget()
    {
        // EuiManager registers the session after Opened returns. Close only once registration is complete.
        Robust.Shared.Timing.Timer.Spawn(TimeSpan.Zero, () =>
        {
            if (!IsShutDown)
                Close();
        });
    }

    /// <summary>
    /// Exposes only validated implants and status effects referenced by jobs, not arbitrary job hooks.
    /// </summary>
    private HashSet<OutfitJobEffect> GetAvailableJobEffects()
    {
        if (_availableJobEffects != null)
            return _availableJobEffects;

        var catalogue = new HashSet<OutfitJobEffect>();
        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>())
        {
            foreach (var special in job.Special)
            {
                if (special is AddImplantSpecial implants)
                {
                    foreach (var id in implants.Implants)
                    {
                        if (_prototypes.TryIndex(id, out var prototype) && !prototype.Abstract &&
                            prototype.TryComp<SubdermalImplantComponent>(out _, _components))
                            catalogue.Add(new(OutfitJobEffectKind.Implant, id));
                    }
                }
                else if (special is ApplyStatusEffectSpecial statuses)
                {
                    foreach (var id in statuses.StatusEffects)
                    {
                        if (_prototypes.TryIndex(id, out var prototype) && !prototype.Abstract &&
                            prototype.TryComp<StatusEffectComponent>(out _, _components))
                            catalogue.Add(new(OutfitJobEffectKind.Status, id));
                    }
                }
            }
        }

        return _availableJobEffects = catalogue;
    }

    private bool ValidateJobEffects(EntityUid target, bool asJob, OutfitJobEffect[]? effects)
    {
        if (effects is not { Length: > 0 })
            return true;

        if (asJob || effects.Length > OutfitJobEffect.MaxSelection || !_entities.HasComponent<MobStateComponent>(target))
            return false;

        var seen = new HashSet<OutfitJobEffect>();
        foreach (var effect in effects)
        {
            if (effect.Prototype.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !seen.Add(effect) || !GetAvailableJobEffects().Contains(effect))
                return false;
        }

        return true;
    }

    private bool ApplyJobEffects(EntityUid target, OutfitJobEffect[]? effects, out bool changed)
    {
        changed = false;
        if (effects is not { Length: > 0 })
            return true;

        var succeeded = true;

        var implants = _entities.System<SharedSubdermalImplantSystem>();
        var status = _entities.System<StatusEffectsSystem>();
        foreach (var effect in effects)
        {
            bool applied;
            switch (effect.Kind)
            {
                case OutfitJobEffectKind.Implant:
                    if (_entities.TryGetComponent<ImplantedComponent>(target, out var existing) &&
                        existing.ImplantContainer.ContainedEntities.Any(item =>
                            _entities.TryGetComponent<MetaDataComponent>(item, out var metadata) &&
                            metadata.EntityPrototype?.ID == effect.Prototype.Id))
                        continue;

                    applied = implants.AddImplant(target, effect.Prototype) != null;
                    break;
                case OutfitJobEffectKind.Status:
                    applied = status.TrySetStatusEffectDuration(target, effect.Prototype);
                    break;
                default:
                    return false;
            }

            changed |= applied;
            succeeded &= applied;
        }

        _logs.Add(LogType.AdminCommands, LogImpact.Medium,
            $"Admin {Player.Name} requested outfit effects for {_entities.ToPrettyString(target)}: {string.Join(", ", effects.Select(x => x.Prototype.Id))}; complete: {succeeded}");
        return succeeded;
    }
}

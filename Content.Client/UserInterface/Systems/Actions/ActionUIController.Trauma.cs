using System.Linq;
using Content.Shared.Actions.Components;
using Content.Trauma.Common.Wizard;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController : IOnSystemChanged<CommonActionSpellSystem>
{
    private List<EntityUid?> _actions = new();
    private readonly Dictionary<EntityUid, List<EntityUid?>> _savedActions = new();

    private void OnActionsSaved(EntityUid entity)
    {
        if (entity == default)
            return;

        if (_actions.Count == 0)
            return;

        // Arcane-Edit-Start: A revoke can arrive before detachment; this was a reserved hotkey, not a manual gap.
        var saved = new List<EntityUid?>(_actions);
        foreach (var (slot, reserved) in _removedActionSlots)
        {
            if (slot < saved.Count && saved[slot] == null)
                saved[slot] = reserved.Action;
        }
        _savedActions[entity] = saved;
        // Arcane-Edit-End
    }

    private void OnActionsLoaded(EntityUid entity)
    {
        if (entity == default)
        {
            _savedActions.Remove(entity);
            return;
        }

        if (_playerManager.LocalEntity == null)
            return;
        var localEntity = _playerManager.LocalEntity.Value;

        if (!_savedActions.TryGetValue(entity, out var savedActions))
            return;
        if (savedActions.Count == 0 || (_actions.Count == 0 && entity != localEntity) || _actions.SequenceEqual(savedActions)) // Arcane-Edit: Empty > allow late same-body grants
            return;
        var metaQuery = EntityManager.GetEntityQuery<MetaDataComponent>();
        var actionQuery = EntityManager.GetEntityQuery<ActionComponent>();

        (EntityUid?, Type)? GetActionContainerAndType(EntityUid action)
        {
            if (actionQuery.TryComp(action, out var actionComp))
                return (actionComp.Container, typeof(ActionComponent));
            return null;
        }

        bool IdsEqual(EntityUid? a, EntityUid? b)
        {
            if (a == null && b == null)
                return true;
            if (a == null || b == null)
                return false;
            if (a.Value == b.Value)
                return true;
            if (entity == localEntity) // Action EntityUids are not equal but this is the same entity
                return false;
            if (!metaQuery.TryGetComponent(a.Value, out var metaA) ||
                !metaQuery.TryGetComponent(b.Value, out var metaB))
                return false;
            if (metaA.EntityPrototype?.ID != metaB.EntityPrototype?.ID)
                return false;

            var containerAndTypeA = GetActionContainerAndType(a.Value);
            var containerAndTypeB = GetActionContainerAndType(b.Value);

            if (containerAndTypeA == null || containerAndTypeB == null)
                return false;
            var (containerA, typeA) = containerAndTypeA.Value;
            var (containerB, typeB) = containerAndTypeB.Value;
            if (typeA != typeB)
                return false;
            if (containerA == containerB)
                return true;
            // Container for entity before ling polymorph is null for some reason
            return containerA == localEntity && containerB == null || containerA == null && containerB == localEntity;
        }

        List<EntityUid?> newActions = new();
        foreach (var savedAction in savedActions)
        {
            // Arcane-Edit-Start: Keep manual gaps and let a late re-grant reclaim its own hotkey on the same body.
            var match = _actions.FirstOrDefault(x => IdsEqual(x, savedAction));
            if (match == null && entity == localEntity && savedAction is { } pending && actionQuery.TryComp(pending, out _))
            {
                _removedActionSlots[newActions.Count] = new RemovedActionSlot(pending, null);
            }
            newActions.Add(match);
            // Arcane-Edit-End
        }
        var addedActions = _actions.Except(newActions).Where(action => action != null); // Arcane-Edit: Append only actions, not spare empty slots
        _actions = newActions.Concat(addedActions).ToList();
        OnActionsUpdated();
        _savedActions.Remove(entity);
    }

    public void OnSystemLoaded(CommonActionSpellSystem system)
    {
        system.StopTargeting += StopTargeting;
    }

    public void OnSystemUnloaded(CommonActionSpellSystem system)
    {
        system.StopTargeting -= StopTargeting;
    }
}

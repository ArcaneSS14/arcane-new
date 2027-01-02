using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Veil.Cult.Components;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.Server.Veil.Cult;

public sealed partial class VeilCultSystem
{
    private const string InteractionCogSlotId = "integration_cog";

    private void InitializeApcCog()
    {
        SubscribeLocalEvent<ApcComponent, ItemSlotInsertAttemptEvent>(OnApcCogInsertAttempt);
        SubscribeLocalEvent<ApcComponent, ItemSlotEjectAttemptEvent>(OnApcCogEjectAttempt);
        SubscribeLocalEvent<ApcComponent, EntInsertedIntoContainerMessage>(OnApcCogInserted);
        SubscribeLocalEvent<ApcComponent, EntRemovedFromContainerMessage>(OnApcCogRemoved);
    }

    private void OnApcCogInsertAttempt(Entity<ApcComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (args.Slot.ID != InteractionCogSlotId || args.User is not { } user)
            return;

        if (!TryComp<WiresPanelComponent>(ent.Owner, out var panel) || !panel.Open)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-apc-panel-closed"), ent.Owner, user);
            args.Cancelled = true;
            return;
        }

        var nearbyCogs = _entityLookup.GetEntitiesInRange<InteractionCogInfectedComponent>(
            Transform(ent.Owner).Coordinates,
            1.5f);
        if (nearbyCogs.Any())
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-apc-cog-nearby"), ent.Owner, user);
            args.Cancelled = true;
        }
    }

    private void OnApcCogEjectAttempt(Entity<ApcComponent> ent, ref ItemSlotEjectAttemptEvent args)
    {
        if (args.Slot.ID != InteractionCogSlotId || args.User is not { } user)
            return;

        if (!TryComp<WiresPanelComponent>(ent.Owner, out var panel) || !panel.Open)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-apc-panel-closed"), ent.Owner, user);
            args.Cancelled = true;
        }
    }

    private void OnApcCogInserted(Entity<ApcComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == InteractionCogSlotId)
            EnsureComp<InteractionCogInfectedComponent>(ent.Owner);
    }

    private void OnApcCogRemoved(Entity<ApcComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == InteractionCogSlotId)
            RemComp<InteractionCogInfectedComponent>(ent.Owner);
    }
}

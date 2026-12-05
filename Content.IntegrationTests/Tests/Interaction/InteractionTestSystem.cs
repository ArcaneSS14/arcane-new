using System.Collections.Generic;
using Content.Server.Construction;
using Content.Shared.Construction;
using Robust.Shared.GameObjects;
// Arcane-Start
using Content.Shared.Storage;
using Content.Shared.Hands;
using Robust.Shared.Containers;
// Arcane-End

namespace Content.IntegrationTests.Tests.Interaction;

/// <summary>
///     System for listening to events that get raised when construction entities change.
///     In particular, when construction ghosts become real entities, and when existing entities get replaced with
///     new ones.
/// </summary>
public sealed partial class InteractionTestSystem : EntitySystem
{
    public Dictionary<int, NetEntity> Ghosts = new();
    public Dictionary<NetEntity, NetEntity> EntChanges = new();
    // Arcane-Start
    public readonly List<StorageVisualFeedbackEvent> StorageFeedback = new();
    public readonly List<EntityUid> PlacedItems = new();
    public EntityUid? RejectContainerOwner;
    public int ContainerInsertChecks;
    // Arcane-End

    public override void Initialize()
    {
        SubscribeNetworkEvent<AckStructureConstructionMessage>(OnAck);
        SubscribeLocalEvent<ConstructionChangeEntityEvent>(OnEntChange);
        // Arcane-Start
        SubscribeLocalEvent<StorageComponent, StorageVisualFeedbackEvent>(OnStorageFeedback);
        SubscribeLocalEvent<MetaDataComponent, DeliberateItemPlacementEvent>(OnPlaced);
        SubscribeLocalEvent<ContainerManagerComponent, ContainerIsInsertingAttemptEvent>(OnContainerInsert);
        // Arcane-End
    }

    // Arcane-Start
    private void OnStorageFeedback(Entity<StorageComponent> ent, ref StorageVisualFeedbackEvent ev) => StorageFeedback.Add(ev);
    private void OnPlaced(Entity<MetaDataComponent> ent, ref DeliberateItemPlacementEvent ev) => PlacedItems.Add(ent);

    private void OnContainerInsert(Entity<ContainerManagerComponent> ent, ref ContainerIsInsertingAttemptEvent ev)
    {
        // Simulate a container refusing the actual transfer after its initial preflight check.
        if (ent.Owner == RejectContainerOwner && ++ContainerInsertChecks == 2)
            ev.Cancel();
    }

    // Arcane-End

    private void OnEntChange(ConstructionChangeEntityEvent ev)
    {
        Assert.That(!IsClientSide(ev.Old) && !IsClientSide(ev.New));
        EntChanges[GetNetEntity(ev.Old)] = GetNetEntity(ev.New);
    }

    private void OnAck(AckStructureConstructionMessage ev)
    {
        if (ev.Uid != null)
            Ghosts[ev.GhostId] = ev.Uid.Value;
    }
}

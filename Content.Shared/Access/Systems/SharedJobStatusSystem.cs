using Content.Shared.Access.Components;
using Content.Shared.Hands;
using Content.Shared.Inventory.Events;
using Content.Shared.PDA;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedJobStatusSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _accessReader = default!;

    private static readonly ProtoId<JobIconPrototype> JobIconForNoId = "JobIconNoId";

    public override void Initialize()
    {
        base.Initialize();

        // if the mob picks up, drops or (un)equips a pda or Id card then update their crew status
        SubscribeLocalEvent<JobStatusComponent, DidEquipEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, DidEquipHandEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, DidUnequipEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, DidUnequipHandEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, ActiveHandChangedEvent>(OnActiveHandChanged); // Arcane
    }

    // Arcane-Start
    private void OnActiveHandChanged(Entity<JobStatusComponent> ent, ref ActiveHandChangedEvent args)
        => UpdateStatus(ent.AsNullable());
    // Arcane-End

    /// <summary>
    /// Updates this mob's job and crew status depending on their currently equipped or held pda or Id card.
    /// </summary>
    public void UpdateStatus(Entity<JobStatusComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        // Arcane-Edit-Start: Share the HUD's actual card, including a different card with the same icon.
        var hasCard = TryGetStatusIdCard(ent.Owner, out var card);
        var iconId = hasCard ? card.Comp.JobIcon : JobIconForNoId;

        var isCrew = ProtoMan.Index(iconId).IsCrewJob;
        if (ent.Comp.JobStatusIcon != iconId || ent.Comp.IsCrew != isCrew)
        {
            ent.Comp.JobStatusIcon = iconId;
            ent.Comp.IsCrew = isCrew;
            Dirty(ent);
        }

        var updated = new JobStatusUpdatedEvent(hasCard ? card.Owner : null);
        RaiseLocalEvent(ent.Owner, ref updated);
        // Arcane-Edit-End
    }

    // Arcane-Start
    /// <summary>
    /// Resolves the same first applicable ID as the job status HUD.
    /// </summary>
    public bool TryGetStatusIdCard(EntityUid uid, out Entity<IdCardComponent> card)
    {
        if (_accessReader.FindAccessItemsInventory(uid, out var items))
        {
            foreach (var item in items)
            {
                if (TryComp<IdCardComponent>(item, out var id))
                {
                    card = (item, id);
                    return true;
                }

                if (TryComp<PdaComponent>(item, out var pda)
                    && pda.ContainedId is { } contained
                    && TryComp<IdCardComponent>(contained, out id))
                {
                    card = (contained, id);
                    return true;
                }
            }
        }

        card = default;
        return false;
    }
    // Arcane-End

    /// <summary>
    /// Updates the job status of the entity wearing/holding the given ID card.
    /// </summary>
    public void UpdateIdHolderStatus(EntityUid idCard)
    {
        var holder = Transform(idCard).ParentUid;

        // ID is inside a PDA, ascend to whoever is wearing/holding the PDA.
        if (HasComp<PdaComponent>(holder))
            holder = Transform(holder).ParentUid;

        UpdateStatus(holder);
    }
}

// Arcane-Start
[ByRefEvent]
public readonly record struct JobStatusUpdatedEvent(EntityUid? Card);
// Arcane-End

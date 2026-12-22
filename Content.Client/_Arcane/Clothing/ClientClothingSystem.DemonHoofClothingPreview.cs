using Content.Client.Body;
using Content.Client.Humanoid;
using Content.Shared.Body;
using Content.Shared.Clothing.Components;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;

namespace Content.Client.Clothing;

public sealed partial class ClientClothingSystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private VisualBodySystem _visualBody = default!;

    private readonly Dictionary<EntityUid, Sex> _hoofFits = new();
    private readonly HashSet<EntityUid> _pendingHoofFits = new();
    private readonly List<EntityUid> _hoofFitBatch = new();

    [SubscribeLocalEvent]
    private void OnDemonHoofBodyLayersChanged(Entity<HumanoidProfileComponent> ent, ref VisualBodyLayersChangedEvent args)
        => QueueHoofFit(ent);

    [SubscribeLocalEvent]
    private void OnDemonHoofProfileState(Entity<HumanoidProfileComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _visualBody.RefreshArcanaLegAppearance(ent.Owner);
        QueueHoofFit(ent);
    }

    [SubscribeLocalEvent]
    private void OnDemonHoofProfileShutdown(Entity<HumanoidProfileComponent> ent, ref ComponentShutdown args)
    {
        if (_hoofFits.ContainsKey(ent))
            _pendingHoofFits.Add(ent);
    }

    private void QueueHoofFit(Entity<HumanoidProfileComponent> ent)
    {
        if (ent.Comp.Species.Id == "Demon" || _hoofFits.ContainsKey(ent))
            _pendingHoofFits.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pendingHoofFits.Count == 0)
            return;

        // Container membership and organ state can arrive in either order within a tick.
        _hoofFitBatch.AddRange(_pendingHoofFits);
        _pendingHoofFits.Clear();
        foreach (var wearer in _hoofFitBatch)
            RefreshHoofFit(wearer);
        _hoofFitBatch.Clear();
    }

    internal void RefreshHoofFit(EntityUid wearer)
    {
        if (TerminatingOrDeleted(wearer))
        {
            _hoofFits.Remove(wearer);
            return;
        }

        Sex? current = null;
        if (TryComp<HumanoidProfileComponent>(wearer, out var profile)
            && profile.Species.Id == "Demon"
            && _visualBody.GetArcanaLegAppearance(wearer) is { Hoofed: true }
            && DemonHoofAnatomy.CanUsePairedFootwear(_body, EntityManager, wearer))
            current = profile.Sex;

        var previous = _hoofFits.TryGetValue(wearer, out var old) ? old : (Sex?) null;
        if (previous == current)
            return;

        if (current is { } sex)
            _hoofFits[wearer] = sex;
        else
            _hoofFits.Remove(wearer);

        Refresh(Jumpsuit);
        Refresh("shoes");

        void Refresh(string slot)
        {
            if (_inventorySystem.TryGetSlotEntity(wearer, slot, out var item))
                RenderEquipment(wearer, item.Value, slot);
        }
    }

    private DisplacementData? GetDemonHoofDisplacement(
        EntityUid wearer, InventoryComponent inventory, ClothingComponent clothing, string slot)
    {
        if (slot is not (Jumpsuit or "shoes") || inventory.HoofDisplacements is not { } maps
            || !_hoofFits.TryGetValue(wearer, out var sex))
            return null;

        var key = slot switch
        {
            Jumpsuit when sex is Sex.Female or Sex.Futanari => "jumpsuit-female",
            Jumpsuit => Jumpsuit,
            _ => clothing.HoofFit ?? "shoes",
        };
        return maps.GetValueOrDefault(key);
    }
}

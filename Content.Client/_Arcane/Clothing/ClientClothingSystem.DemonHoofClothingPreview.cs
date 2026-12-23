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

    /// <summary>
    /// Selects clothing visuals for the displayed species when using the paired hoof fit.
    /// Other slots and incomplete or ordinary legs continue to use the real inventory.
    /// </summary>
    public string? GetEquipmentVisualSpeciesId(EntityUid wearer, InventoryComponent inventory, string slot)
        => GetDemonHoofVisualInventory(wearer, slot) is { } visualInventory
            ? visualInventory.SpeciesId
            : inventory.SpeciesId;

    private InventoryComponent? GetDemonHoofVisualInventory(EntityUid wearer, string slot)
    {
        // Read appearance data from the doll without modifying the real inventory.
        if (slot is not (Jumpsuit or "shoes") || !_hoofFits.ContainsKey(wearer)
            || !TryComp<HumanoidProfileComponent>(wearer, out var profile)
            || profile.Species.Id != "Demon"
            || !ProtoMan.TryIndex(profile.Species, out var species)
            || !ProtoMan.TryIndex(species.DollPrototype, out var doll)
            || !doll.TryComp<InventoryComponent>(out var dollInventory, Factory)
            || dollInventory.HoofDisplacements is null)
            return null;

        return dollInventory;
    }

    private DisplacementData? GetDemonHoofDisplacement(
        EntityUid wearer, ClothingComponent clothing, string slot)
    {
        if (!_hoofFits.TryGetValue(wearer, out var sex)
            || GetDemonHoofVisualInventory(wearer, slot)?.HoofDisplacements is not { } maps)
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

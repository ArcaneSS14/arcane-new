using Content.Arcane.Common.Clothing;
using Content.Client.Body;
using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client.Clothing;

/// <summary>Local marker added only to the character editor's Demon dummy.</summary>
[RegisterComponent, UnsavedComponent]
internal sealed partial class DemonHoofClothingPreviewComponent : Component
{
    internal Sex? HoofedSex;
}

public sealed partial class ClientClothingSystem
{
    private static readonly EntProtoId DemonHoofDonor = "AppearanceVulpkanin";
    private static readonly ProtoId<ArcanaHoofClothingFitPrototype> DemonHoofFitCatalog = "DefaultArcanaHooves";
    private const string DemonHoofShoes = "shoes";
    private const string DemonHoofFemaleUniform = "_Arcane/Mobs/Species/Demon/hoof-preview-female-displacement.rsi";
    private const string StockFemaleUniform = "Mobs/Species/Human/displacement.rsi";


    // Only networked bodies use this path. Editor dolls still use the explicitly opted-in profile marker.
    private static readonly ProtoId<SpeciesPrototype> DemonSpecies = "Demon";
    private static readonly ProtoId<OrganCategoryPrototype> LeftLeg = "LegLeft";
    private static readonly ProtoId<OrganCategoryPrototype> RightLeg = "LegRight";
    private static readonly ProtoId<OrganCategoryPrototype> LeftFoot = "FootLeft";
    private static readonly ProtoId<OrganCategoryPrototype> RightFoot = "FootRight";

    [Dependency] private BodySystem _body = default!;

    private readonly Dictionary<EntityUid, Sex> _demonHoofRoundFits = new();
    private readonly HashSet<EntityUid> _pendingDemonHoofRoundFits = new();
    private readonly List<EntityUid> _demonHoofRoundFitBatch = new();

    [SubscribeLocalEvent]
    private void OnDemonHoofBodyLayersChanged(Entity<HumanoidProfileComponent> ent, ref VisualBodyLayersChangedEvent args)
        => QueueDemonHoofRoundFit(ent);

    [SubscribeLocalEvent]
    private void OnDemonHoofProfileState(Entity<HumanoidProfileComponent> ent, ref AfterAutoHandleStateEvent args)
        => QueueDemonHoofRoundFit(ent);

    [SubscribeLocalEvent]
    private void OnDemonHoofProfileShutdown(Entity<HumanoidProfileComponent> ent, ref ComponentShutdown args)
    {
        if (_demonHoofRoundFits.ContainsKey(ent))
            _pendingDemonHoofRoundFits.Add(ent);
    }

    private void QueueDemonHoofRoundFit(Entity<HumanoidProfileComponent> ent)
    {
        if (!IsClientSide(ent) && (ent.Comp.Species == DemonSpecies || _demonHoofRoundFits.ContainsKey(ent)))
            _pendingDemonHoofRoundFits.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pendingDemonHoofRoundFits.Count == 0)
            return;

        // Organ states and container membership can arrive in either order. Coalesce the
        // notifications before reading the body's settled shape, and refresh only on a fit change.
        _demonHoofRoundFitBatch.AddRange(_pendingDemonHoofRoundFits);
        _pendingDemonHoofRoundFits.Clear();
        foreach (var wearer in _demonHoofRoundFitBatch)
        {
            if (TerminatingOrDeleted(wearer))
            {
                _demonHoofRoundFits.Remove(wearer);
                continue;
            }

            var previous = _demonHoofRoundFits.TryGetValue(wearer, out var previousSex) ? previousSex : (Sex?) null;
            var current = GetDemonHoofRoundSex(wearer);
            if (current == previous)
                continue;

            if (current is { } sex)
                _demonHoofRoundFits[wearer] = sex;
            else
                _demonHoofRoundFits.Remove(wearer);

            RefreshDemonHoofClothing(wearer);
        }
        _demonHoofRoundFitBatch.Clear();
    }

    private Sex? GetDemonHoofRoundSex(EntityUid wearer)
    {
        if (!TryComp<HumanoidProfileComponent>(wearer, out var profile)
            || profile.Species != DemonSpecies || profile.Sex is not (Sex.Male or Sex.Female or Sex.Futanari))
            return null;

        return HasOnlyShape(LeftLeg, HumanoidVisualLayers.LLegShape, "DemonLLegHoofed")
            && HasOnlyShape(RightLeg, HumanoidVisualLayers.RLegShape, "DemonRLegHoofed")
            && HasOnlyShape(LeftFoot, HumanoidVisualLayers.LFootShape, "DemonLFootHoofed")
            && HasOnlyShape(RightFoot, HumanoidVisualLayers.RFootShape, "DemonRFootHoofed")
            ? profile.Sex
            : null;

        bool HasOnlyShape(ProtoId<OrganCategoryPrototype> category, HumanoidVisualLayers layer, string expected)
            => _body.GetOrgan(wearer, category) is { } organ
                && TryComp<VisualOrganMarkingsComponent>(organ, out var markings)
                && markings.Markings.TryGetValue(layer, out var shapes)
                && shapes.Count == 1
                && shapes[0].MarkingId.Id == expected;
    }

    private ArcanaHoofClothingFit? GetDemonHoofStockFit(string slot, EntityUid item)
    {
        if (MetaData(item).EntityPrototype is not { } itemPrototype
            || !ProtoMan.TryIndex(DemonHoofFitCatalog, out var catalog))
            return null;

        var itemId = new EntProtoId(itemPrototype.ID);
        ArcanaHoofClothingFit? result = null;
        foreach (var fit in catalog.Fits)
        {
            if (fit.Slot != slot || !fit.Items.Contains(itemId))
                continue;

            // Bad or ambiguous data must not change how an item is drawn.
            if (result != null)
                return null;

            result = fit;
        }

        return result;
    }

    internal void RefreshDemonHoofPreviewClothing(EntityUid preview)
    {
        if (HasComp<DemonHoofClothingPreviewComponent>(preview))
            RefreshDemonHoofClothing(preview);
    }

    private void RefreshDemonHoofClothing(EntityUid wearer)
    {
        Refresh(Jumpsuit);
        Refresh(DemonHoofShoes);

        void Refresh(string slot)
        {
            if (_inventorySystem.TryGetSlotEntity(wearer, slot, out var item)
                && GetDemonHoofStockFit(slot, item.Value) is not null)
                RenderEquipment(wearer, item.Value, slot);
        }
    }

    private DisplacementData? GetDemonHoofDisplacement(
        EntityUid wearer, EntityUid item, string slot, GetEquipmentVisualsEvent visuals, SpriteComponent? clothingSprite,
        DisplacementData? stockDisplacement)
    {
        if (slot is not (Jumpsuit or DemonHoofShoes))
            return null;

        var isPreview = TryComp<DemonHoofClothingPreviewComponent>(wearer, out var preview);
        var hoofedSex = isPreview ? preview?.HoofedSex
            : _demonHoofRoundFits.TryGetValue(wearer, out var roundSex) ? roundSex : (Sex?) null;
        if (hoofedSex is not { } fitSex
            || GetDemonHoofStockFit(slot, item) is not { } fit
            || visuals.Layers.Count != (fit.SoleState is null ? 1 : 2))
            return null;

        var resourcePath = SpriteSpecifierSerializer.TextureRoot / fit.Rsi;
        if (!_cache.TryGetResource<RSIResource>(resourcePath, out var resource)
            || resource.RSI.Size.X != fit.Size || resource.RSI.Size.Y != fit.Size)
            return null;

        if (!Matches($"{slot}-0", fit.MainState)
            || fit.SoleState is { } sole && !Matches($"{slot}-1", sole)
            || !ProtoMan.TryIndex(DemonHoofDonor, out var donor)
            || !donor.TryGetComponent<InventoryComponent>(out var inventory, Factory))
            return null;

        var displacements = fitSex == Sex.Male ? inventory.Displacements : inventory.FemaleDisplacements;
        if (displacements.GetValueOrDefault(slot) is not { } source)
            return null;

        // Where the stock female jumpsuit fit applies in-round, preserve its upper rows.
        // The editor's unwarped torso still uses the original preview map.
        var useFemaleUniform = fitSex != Sex.Male && slot == Jumpsuit;
        var useRoundFemaleUniform = !isPreview && useFemaleUniform
            && stockDisplacement?.SizeMaps.Count == 1
            && stockDisplacement.SizeMaps.GetValueOrDefault(32) is { } stockMap
            && stockMap.State == "jumpsuit-female" && stockMap.RsiPath == StockFemaleUniform;
        if (stockDisplacement is not null && !useRoundFemaleUniform && (!isPreview || useFemaleUniform))
            return null;

        var mapState = useRoundFemaleUniform ? "jumpsuit-female-round"
            : useFemaleUniform ? "jumpsuit-female" : fit.MapState;
        var mapRsi = useFemaleUniform ? DemonHoofFemaleUniform : fit.MapRsi;
        if (mapState is not null
            && (mapRsi is null || source.SizeMaps.GetValueOrDefault(32)?.State != (useFemaleUniform ? "jumpsuit-female" : "shoes")
                || !_cache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / mapRsi, out var map)
                || map.RSI.Size.X != fit.Size || map.RSI.Size.Y != fit.Size
                || !map.RSI.TryGetState(mapState, out var state)
                || state.RsiDirections != RsiDirectionType.Dir4 || state.IsAnimated))
            return null;

        // The native renderer initializes shader parameters on these layers.
        // Clone before giving them to it; never modify the species prototype's data.
        var copy = new DisplacementData(source);
        foreach (var (size, layer) in source.SizeMaps)
            copy.SizeMaps[size] = _seriMan.CreateCopy(layer, notNullableOverride: true);

        if (mapState is not null)
        {
            // The renderer still needs the required 32px default; only the checked 64px art uses
            // the dedicated 64px map. No stretched default is used for that shoe.
            var mapLayer = fit.Size == 32
                ? copy.SizeMaps[32]
                : _seriMan.CreateCopy(source.SizeMaps[32], notNullableOverride: true);
            mapLayer.RsiPath = mapRsi;
            mapLayer.State = mapState;
            copy.SizeMaps[fit.Size] = mapLayer;
        }

        return copy;

        bool Matches(string key, string state)
        {
            if (!resource.RSI.TryGetState(state, out var rsiState)
                || rsiState.RsiDirections != RsiDirectionType.Dir4 || rsiState.IsAnimated)
                return false;

            var found = false;
            foreach (var (layerKey, layer) in visuals.Layers)
            {
                if (layerKey != key)
                    continue;

                var path = layer.RsiPath ?? clothingSprite?.BaseRSI?.Path.ToString();
                if (found || layer.State != state || layer.TexturePath != null
                    || path != fit.Rsi && path != resourcePath.ToString())
                    return false;

                found = true;
            }

            return found;
        }
    }
}

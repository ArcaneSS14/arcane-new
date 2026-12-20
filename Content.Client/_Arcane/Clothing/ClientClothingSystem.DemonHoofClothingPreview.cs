using Content.Shared.Clothing;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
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
    private const string DemonHoofShoes = "shoes";
    private const string DemonHoofFemaleUniform = "_Arcane/Mobs/Species/Demon/hoof-preview-female-displacement.rsi";
    private const string DemonHoofFootwear = "_Arcane/Mobs/Species/Demon/hoof-preview-footwear.rsi";
    private const string DemonHoofLargeFootwear = "_Arcane/Mobs/Species/Demon/hoof-preview-footwear-large.rsi";
    private const string DemonHoofStockUniform = "Clothing/Uniforms/Jumpsuit/color.rsi";
    private const string DemonHoofStockShoes = "Clothing/Shoes/color.rsi";
    private const string Feet = "equipped-FEET";

    // Only the checked loadout art opts in. Do not copy an item by parent or match it by size alone.
    private readonly record struct DemonHoofStockFit(
        string Rsi, string MainState, string? SoleState = null, string? MapState = null, int Size = 32);

    private static DemonHoofStockFit? GetDemonHoofStockFit(string slot, string? prototype) => (slot, prototype) switch
    {
        (Jumpsuit, "ClothingUniformJumpsuitColorWhite") => new(DemonHoofStockUniform, "white-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorGrey") => new(DemonHoofStockUniform, "grey-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorBlack") => new(DemonHoofStockUniform, "black-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorBlue") => new(DemonHoofStockUniform, "blue-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorDarkBlue") => new(DemonHoofStockUniform, "darkblue-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorTeal") => new(DemonHoofStockUniform, "aqua-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorGreen") => new(DemonHoofStockUniform, "green-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorDarkGreen") => new(DemonHoofStockUniform, "darkgreen-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorOrange") => new(DemonHoofStockUniform, "orange-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorPink") => new(DemonHoofStockUniform, "pink-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorRed") => new(DemonHoofStockUniform, "lightred-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorYellow") => new(DemonHoofStockUniform, "yellow-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorPurple") => new(DemonHoofStockUniform, "purple-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorLightBrown") => new(DemonHoofStockUniform, "lightbrown-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorBrown") => new(DemonHoofStockUniform, "brown-equipped-INNERCLOTHING"),
        (Jumpsuit, "ClothingUniformJumpsuitColorMaroon") => new(DemonHoofStockUniform, "red-equipped-INNERCLOTHING"),

        (DemonHoofShoes, "ClothingShoesColorBlack" or "ClothingShoesColorBlue" or "ClothingShoesColorBrown"
            or "ClothingShoesColorGreen" or "ClothingShoesColorOrange" or "ClothingShoesColorRed"
            or "ClothingShoesColorYellow" or "ClothingShoesColorPurple")
            => new(DemonHoofStockShoes, Feet, "soles-equipped-FEET"),
        (DemonHoofShoes, "ClothingShoesColorWhite") => new(DemonHoofStockShoes, Feet, "contrastedsoles-equipped-FEET"),

        (DemonHoofShoes, "ClothingShoesBootsWork") => new("Clothing/Shoes/Boots/workboots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsWinter") => new("Clothing/Shoes/Boots/winterboots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsWinterCargo") => new("Clothing/Shoes/Boots/winterbootscargo.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsWinterEngi") => new("Clothing/Shoes/Boots/winterbootsengi.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsWinterMed") => new("Clothing/Shoes/Boots/winterbootsmed.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsWinterSci") => new("Clothing/Shoes/Boots/winterbootssci.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsWinterSec") => new("Clothing/Shoes/Boots/winterbootssec.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsCombat") => new("Clothing/Shoes/Boots/combatboots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsJack") => new("Clothing/Shoes/Boots/jackboots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsJackAdvancedFilled") => new("_Goobstation/Clothing/Shoes/Boots/advanced_jackboots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsJackGaloshes") => new("_Goobstation/Clothing/Shoes/Boots/jackgaloshes.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesWorkerBoots") => new("_Arcane/Clothing/Shoes/Sponsor/worker_boots.rsi", Feet),

        // Additional footwear from the editor's job loadouts.
        (DemonHoofShoes, "ClothingShoesBootsLaceup") => new("Clothing/Shoes/Boots/laceups.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesChef") => new("Clothing/Shoes/Specific/chef.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesLeather") => new("Clothing/Shoes/Misc/leather.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsJackTall") => new("_Arcane/Clothing/Shoes/Boots/jackboots_tall.rsi", Feet, MapState: "shoes-cuff"),
        (DemonHoofShoes, "ClothingShoesBootsJackTallHeels") => new("_Arcane/Clothing/Shoes/Boots/jackboots_heels_tall.rsi", Feet, MapState: "shoes-cuff"),
        (DemonHoofShoes, "ClothingShoesBootsJackToeless") => new("_Arcane/Clothing/Shoes/Boots/jackboots_toeless.rsi", Feet, MapState: "shoes-open"),
        (DemonHoofShoes, "ClothingShoesGaloshes") => new("Clothing/Shoes/Specific/galoshes.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesQMBoots") => new("_Arcane/Clothing/Shoes/Sponsor/QM_boots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesSandalsBlack") => new("Clothing/Shoes/Misc/sandals.rsi", Feet, MapState: "shoes-open"),
        (DemonHoofShoes, "ClothingShoesSandalsBrown") => new("Clothing/Shoes/Misc/sandals.rsi", Feet, MapState: "shoes-open"),
        (DemonHoofShoes, "ClothingShoesBootsCowboyBrown") => new("Clothing/Shoes/Boots/cowboybootsbrown.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesBootsSalvage") => new("Clothing/Shoes/Boots/explorer.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesClown") => new("Clothing/Shoes/Specific/clown.rsi", Feet, MapState: "shoes-wide"),
        (DemonHoofShoes, "ClothingShoesJester") => new("Clothing/Shoes/Specific/jester.rsi", Feet, MapState: "shoes-wide"),
        (DemonHoofShoes, "ClothingShoesJesters") => new("_Arcane/Clothing/Shoes/Sponsor/jester_shoes.rsi", Feet, MapState: "shoes-wide"),
        (DemonHoofShoes, "ClothingShoesHighheelBoots") => new("Clothing/Shoes/Boots/highheelboots.rsi", Feet, MapState: "shoes-cuff"),
        (DemonHoofShoes, "ClothingShoesMusicianBoots") => new("_Arcane/Clothing/Shoes/Sponsor/musician_boots.rsi", Feet),
        (DemonHoofShoes, "ClothingShoesOldFashionedMedical") => new("_Arcane/Clothing/Shoes/Sponsor/livsey.rsi", Feet, MapState: "shoes-wide"),
        (DemonHoofShoes, "ClothingShoesTwilightSparkle") => new("_Arcane/Clothing/Shoes/Sponsor/twilight_sparkle.rsi", Feet, MapState: "shoes-cuff"),
        (DemonHoofShoes, "ClothingShoesBootsCommandMaid") => new("_Arcane/Clothing/Shoes/Boots/command_maid_shoes.rsi", Feet, MapState: "shoes-maid", Size: 64),
        _ => null,
    };

    internal void RefreshDemonHoofPreviewClothing(EntityUid preview)
    {
        if (!HasComp<DemonHoofClothingPreviewComponent>(preview))
            return;

        Refresh(Jumpsuit);
        Refresh(DemonHoofShoes);

        void Refresh(string slot)
        {
            if (_inventorySystem.TryGetSlotEntity(preview, slot, out var item)
                && GetDemonHoofStockFit(slot, MetaData(item.Value).EntityPrototype?.ID) is not null)
                RenderEquipment(preview, item.Value, slot);
        }
    }

    private DisplacementData? GetDemonHoofPreviewDisplacement(
        EntityUid wearer, EntityUid item, string slot, GetEquipmentVisualsEvent visuals, SpriteComponent? clothingSprite,
        DisplacementData? stockDisplacement)
    {
        if (slot is not (Jumpsuit or DemonHoofShoes)
            || !TryComp<DemonHoofClothingPreviewComponent>(wearer, out var preview) || preview.HoofedSex is not { } fitSex
            || GetDemonHoofStockFit(slot, MetaData(item).EntityPrototype?.ID) is not { } fit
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

        // The editor sets the organ sex, not the clothing profile sex. Keep its stock torso
        // by leaving rows 0-21 unchanged, and apply the Vulpkanin female fit below.
        // If a stock map already applies, keep it instead of replacing its torso fit.
        var useFemaleUniform = fitSex != Sex.Male && slot == Jumpsuit;
        if (useFemaleUniform && stockDisplacement is not null)
            return null;

        var mapState = useFemaleUniform ? "jumpsuit-female" : fit.MapState;
        var mapRsi = useFemaleUniform ? DemonHoofFemaleUniform
            : fit.Size == 64 ? DemonHoofLargeFootwear : DemonHoofFootwear;
        if (mapState is not null
            && (source.SizeMaps.GetValueOrDefault(32)?.State != (useFemaleUniform ? "jumpsuit-female" : "shoes")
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

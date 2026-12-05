using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using System.Linq;

namespace Content.Arcane.Shared.Botany;

/// <summary>
/// Read-only observations of the nearby scanned target. Genetic data remains owned by the native analyzer.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlantAnalyzerReportState(
    string? targetName,
    PlantAnalyzerPlantReport? plant,
    PlantAnalyzerTrayReport? tray,
    PlantAnalyzerProduceReport? produce = null) : BoundUserInterfaceState
{
    public readonly string? TargetName = targetName;
    public readonly PlantAnalyzerPlantReport? Plant = plant;
    public readonly PlantAnalyzerTrayReport? Tray = tray;
    public readonly PlantAnalyzerProduceReport? Produce = produce;

    public override bool Equals(object? obj) => obj is PlantAnalyzerReportState other &&
        TargetName == other.TargetName && Plant == other.Plant && Tray == other.Tray && Produce == other.Produce;

    public override int GetHashCode() => HashCode.Combine(TargetName, Plant, Tray, Produce);
}

[Serializable, NetSerializable]
public sealed record PlantAnalyzerPlantReport(
    string Name, int Age, float Health, float MaxHealth, bool Dead, bool Harvestable,
    float MutationLevel, float MaxMutationLevel);

[Serializable, NetSerializable]
public sealed record PlantAnalyzerTrayReport(
    float Water, float MaxWater, float Nutrition, float MaxNutrition,
    float Weeds, float MaxWeeds, float Pests, float MaxPests, float Toxins, float MaxToxins,
    List<PlantAnalyzerSoilReagent> Reagents)
{
    public bool Equals(PlantAnalyzerTrayReport? other) => other != null &&
        (Water, MaxWater, Nutrition, MaxNutrition, Weeds, MaxWeeds, Pests, MaxPests, Toxins, MaxToxins).Equals(
            (other.Water, other.MaxWater, other.Nutrition, other.MaxNutrition, other.Weeds, other.MaxWeeds,
                other.Pests, other.MaxPests, other.Toxins, other.MaxToxins)) &&
        Reagents.SequenceEqual(other.Reagents);

    public override int GetHashCode() => HashCode.Combine(
        (Water, MaxWater, Nutrition, MaxNutrition, Weeds, MaxWeeds, Pests, MaxPests, Toxins, MaxToxins), Reagents.Count);
}

[Serializable, NetSerializable]
public readonly record struct PlantAnalyzerSoilReagent(ProtoId<ReagentPrototype> Reagent, FixedPoint2 Quantity);

[Serializable, NetSerializable]
public sealed record PlantAnalyzerProduceReport(
    bool Harvested, List<PlantAnalyzerSoilReagent> Reagents, bool PreservesInitialMixture = false)
{
    public bool Equals(PlantAnalyzerProduceReport? other) => other != null &&
        Harvested == other.Harvested && PreservesInitialMixture == other.PreservesInitialMixture &&
        Reagents.SequenceEqual(other.Reagents);

    public override int GetHashCode() => HashCode.Combine(Harvested, PreservesInitialMixture, Reagents.Count);
}

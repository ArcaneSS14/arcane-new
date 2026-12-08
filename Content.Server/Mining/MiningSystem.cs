using Content.Shared.Destructible;
using Content.Shared.Mining;
using Content.Shared.Mining.Components;
using Content.Shared.Random;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Mining;

/// <summary>
/// This handles creating ores when the entity is destroyed.
/// </summary>
public sealed partial class MiningSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<OreVeinComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<OreVeinComponent, DestructionEventArgs>(OnDestruction);
    }

    private void OnDestruction(EntityUid uid, OreVeinComponent component, DestructionEventArgs args)
    {
        if (component.CurrentOre == null)
            return;

        var proto = ProtoMan.Index<OrePrototype>(component.CurrentOre);

        if (proto.OreEntity == null)
            return;

        var coords = Transform(uid).Coordinates;
        var modifier = component.Modifier; // Goobstation
        var toSpawn = (int) _random.NextFloat((float) proto.MinOreYield * modifier, (float) (proto.MaxOreYield+1) * modifier); // Goobstation - Apply fortune
        for (var i = 0; i < toSpawn; i++)
        {
            var ore = Spawn(proto.OreEntity, coords.Offset(_random.NextVector2(0.2f))); // Arcane-Edit: expose the exact drop
            // Arcane-Start
            if (args.Gathering is { } gathering)
            {
                var dropped = new MinedOreDropEvent(gathering.Actor, ore);
                RaiseLocalEvent(gathering.Tool, ref dropped);
            }
            // Arcane-End
        }
    }

    private void OnMapInit(EntityUid uid, OreVeinComponent component, MapInitEvent args)
    {
        if (component.CurrentOre != null || component.OreRarityPrototypeId == null || !_random.Prob(component.OreChance))
            return;

        component.CurrentOre = ProtoMan.Index<WeightedRandomOrePrototype>(component.OreRarityPrototypeId).Pick(_random);
    }
}

// Arcane-Start
/// <summary>Raised on the melee tool that mined a vein, carrying the exact entity spawned by the vein.</summary>
[ByRefEvent]
public readonly record struct MinedOreDropEvent(EntityUid Miner, EntityUid Ore);
// Arcane-End

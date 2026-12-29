using Content.Server.Humanoid.Components;
using Content.Server.RandomMetadata;
using Content.Shared.Body;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Random; // Arcane

namespace Content.Server.Humanoid.Systems;

/// <summary>
///     This deals with spawning and setting up random humanoids.
/// </summary>
public sealed partial class RandomHumanoidSystem : EntitySystem
{
    [Dependency] private HumanoidProfileSystem _humanoidProfile = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private IRobustRandom _random = default!; // Arcane

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<RandomHumanoidSpawnerComponent, MapInitEvent>(OnMapInit,
            after: new []{ typeof(RandomMetadataSystem) });
    }

    private void OnMapInit(EntityUid uid, RandomHumanoidSpawnerComponent component, MapInitEvent args)
    {
        QueueDel(uid);
        if (component.SettingsPrototypeId != null)
            SpawnRandomHumanoid(component.SettingsPrototypeId, Transform(uid).Coordinates, MetaData(uid).EntityName);
    }

    public EntityUid SpawnRandomHumanoid(string prototypeId, EntityCoordinates coordinates, string name)
    {
        if (!ProtoMan.TryIndex<RandomHumanoidSettingsPrototype>(prototypeId, out var prototype))
            throw new ArgumentException("Could not get random humanoid settings");

        // <Trauma> - use whitelist instead if it's defined
        // Arcane-Edit-Start
        HumanoidCharacterProfile profile;
        if (prototype.SpeciesWhitelist is { } species)
            profile = HumanoidCharacterProfile.RandomWithSpecies(species);
        else if (prototype.AllowedSpecies is { Count: > 0 } allowed)
            profile = HumanoidCharacterProfile.RandomWithSpecies(_random.Pick(allowed));
        else
            profile = HumanoidCharacterProfile.Random(prototype.SpeciesBlacklist);
        // Arcane-Edit-End
        // </Trauma>
        var speciesProto = ProtoMan.Index<SpeciesPrototype>(profile.Species);
        // Arcane-Start
        if (prototype.HeightRange is { } height)
        {
            var min = MathF.Max(speciesProto.MinScale, height.Min / speciesProto.AverageHeight);
            var max = MathF.Min(speciesProto.MaxScale, height.Max / speciesProto.AverageHeight);
            if (min > max)
                throw new InvalidOperationException($"No valid height for {profile.Species} in {prototype.ID}.");

            profile = profile.WithScale(_random.NextFloat(min, max));
        }
        // Arcane-End
        var humanoid = EntityManager.CreateEntityUninitialized(speciesProto.Prototype, coordinates);

        _metaData.SetEntityName(humanoid, prototype.RandomizeName ? profile.Name : name);

        // <Trauma> - replace null check + dogshit with AddComponents
        EntityManager.AddComponents(humanoid, prototype.Components);
        // </Trauma>

        EntityManager.InitializeAndStartEntity(humanoid);

        _visualBody.ApplyProfileTo(humanoid, profile);
        _humanoidProfile.ApplyProfileTo(humanoid, profile);

        return humanoid;
    }
}

// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Preferences.Managers;
using Content.Shared.Antag;
using Content.Shared.Ghost;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Content.Trauma.Shared.Ghost;
using Robust.Shared.Map;
// Arcane-Start
using Content.Server.Chat.Managers;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
// Arcane-End

namespace Content.Trauma.Server.Ghost;

/// <summary>
/// Handles ghost character dedicated spawners (reinforcements) and antag rules (e.g. ninja)
/// </summary>
public sealed partial class GhostCharacterSpawnerSystem : EntitySystem
{
    [Dependency] private GhostCharacterSystem _character = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private EntityQuery<GhostRoleComponent> _roleQuery = default!;
    // Arcane-Start
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    // Arcane-End

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostCharacterSpawnerComponent, TakeGhostRoleEvent>(OnTakeGhostRole);
        SubscribeLocalEvent<AntagGhostCharacterRuleComponent, AntagSelectEntityEvent>(OnSelectAntag);
    }

    private void OnTakeGhostRole(Entity<GhostCharacterSpawnerComponent> ent, ref TakeGhostRoleEvent args)
    {
        if (args.TookRole ||
            !_roleQuery.TryComp(ent, out var ghostRole) ||
            !_ghostRole.CanTakeGhost(ent, ghostRole))
            return;

        var coords = Transform(ent).Coordinates;
        var user = args.Player.UserId;
        // Arcane-Edit-Start
        Entity<StationRecordsComponent>? recordStation = null;
        if (ent.Comp.RegisterStationRecords)
        {
            if (ghostRole.JobProto is null || _station.GetOwningStation(ent) is not { } station ||
                !TryComp(station, out StationRecordsComponent? records))
            {
                _chat.DispatchServerMessage(args.Player, Loc.GetString("arcane-reinforcement-no-station"), suppressLog: true);
                return;
            }

            recordStation = (station, records);
        }

        var profile = GetDesiredProfile(user);
        if (recordStation is null || _character.GetGhostRoleSlot(user) is null)
            profile ??= HumanoidCharacterProfile.RandomWithSpecies(ent.Comp.DefaultSpecies);

        if (profile is null || recordStation is { } target &&
            (_character.HasCharacterSpawned(user, profile.Name) ||
             _records.GetRecordByName(target.AsNullable(), profile.Name) is not null))
        {
            _chat.DispatchServerMessage(args.Player, Loc.GetString("arcane-reinforcement-character-unavailable"), suppressLog: true);
            return;
        }
        // Arcane-Edit-End

        // no using the same slot twice
        _character.AddSpawnedCharacter(user, profile.Name);
        _character.SendData(args.Player);

        var mob = _spawning.SpawnPlayerMob(coords, null, profile: profile, station: null);
        _transform.AttachToGridOrMap(mob);
        EntityManager.AddComponents(mob, ent.Comp.Components);

        if (ghostRole.JobProto is { } job)
            _spawning.DoJobSpecials(job, mob);

        var ev = new GhostRoleSpawnerUsedEvent(ent, mob);
        RaiseLocalEvent(mob, ref ev, true);

        // Arcane-Edit-Start
        if (recordStation is { } stationRecords)
            _records.CreateGeneralRecord(stationRecords, mob, profile, ghostRole.JobProto?.Id);

        _ghostRole.GhostRoleInternalCreateMindAndTransfer(args.Player, ent, mob, ghostRole);
        // Arcane-Edit-End

        args.TookRole = true;

        ghostRole.Taken = true;

        if (ent.Comp.DeleteOnSpawn)
            QueueDel(ent);
    }

    private void OnSelectAntag(Entity<AntagGhostCharacterRuleComponent> ent, ref AntagSelectEntityEvent args)
    {
        if (args.Handled)
            return;

        HumanoidCharacterProfile? profile = null;
        if (args.Session is {} session)
        {
            var user = session.UserId;
            profile = GetDesiredProfile(user);
            if (profile?.Name is {} name)
            {
                _character.AddSpawnedCharacter(user, name);
                _character.SendData(session);
            }
        }

        profile ??= HumanoidCharacterProfile.RandomWithSpecies(ent.Comp.DefaultSpecies);
        var coords = _transform.ToCoordinates(args.Coords);
        args.Entity = _spawning.SpawnPlayerMob(coords, job: null, profile: profile, station: null);
    }

    public HumanoidCharacterProfile? GetDesiredProfile(NetUserId user)
        => _character.GetGhostRoleSlot(user) is {} slot &&
            _prefs.TryGetCachedPreferences(user, out var prefs) &&
            prefs.Characters.TryGetValue(slot, out var profile)
            ? profile
            : null;
}

#nullable enable
using Content.Server._Arcane.Administration;
using Content.Server.GameTicking.Events;
using Content.Shared.CombatMode;
using Content.Shared.Ghost.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

[RegisterComponent]
public sealed partial class PunishmentDisarmProbeComponent : Component
{
    public float? Chance;
}

/// <summary>
/// Observes the probability produced by the real melee disarm flow without accessing its private calculation.
/// </summary>
public sealed partial class PunishmentDisarmProbeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;

    internal ICommonSession? ObserveJoinsFor;
    internal int RoleChecks;
    internal int? LastGhostRoleCount;
    internal ICommonSession? ObservePunishmentsFor;
    internal int PunishmentChanges;

    public override void Initialize()
    {
        SubscribeLocalEvent<PunishmentDisarmProbeComponent, DisarmedEvent>(OnDisarmed);
        SubscribeLocalEvent<IsRoleAllowedEvent>(OnRoleAllowed);
        if (_net.IsClient)
            SubscribeNetworkEvent<GhostUpdateGhostRoleCountEvent>(OnGhostRoleCount);
        else
            SubscribeLocalEvent<PlayerPunishmentBansChangedEvent>(OnPunishmentChanged);
    }

    private void OnDisarmed(Entity<PunishmentDisarmProbeComponent> ent, ref DisarmedEvent args)
    {
        ent.Comp.Chance = args.DisarmProbability;
    }

    private void OnRoleAllowed(ref IsRoleAllowedEvent args)
    {
        if (args.Player == ObserveJoinsFor)
            RoleChecks++;
    }

    private void OnGhostRoleCount(GhostUpdateGhostRoleCountEvent args)
    {
        LastGhostRoleCount = args.AvailableGhostRoles;
    }

    private void OnPunishmentChanged(ref PlayerPunishmentBansChangedEvent args)
    {
        if (args.Session == ObservePunishmentsFor)
            PunishmentChanges++;
    }
}

#nullable enable
using Content.Server.GameTicking.Events;
using Content.Shared.CombatMode;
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
    internal ICommonSession? ObserveJoinsFor;
    internal int RoleChecks;

    public override void Initialize()
    {
        SubscribeLocalEvent<PunishmentDisarmProbeComponent, DisarmedEvent>(OnDisarmed);
        SubscribeLocalEvent<IsRoleAllowedEvent>(OnRoleAllowed);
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
}

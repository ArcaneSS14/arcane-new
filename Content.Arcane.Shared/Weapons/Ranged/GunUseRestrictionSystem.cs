using Content.Shared.AlertLevel;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Station.Systems;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Content.Trauma.Shared.Genetics.Mutations;

namespace Content.Arcane.Shared.Weapons.Ranged;

public sealed partial class GunUseRestrictionSystem : EntitySystem
{
    private const SlotFlags EquippedSlots = SlotFlags.WITHOUT_POCKET & ~SlotFlags.SUITSTORAGE;

    [Dependency] private EntityWhitelistSystem _whitelists = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AlertLevelSystem _alerts = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private MutationSystem _mutation = default!;
    [Dependency] private MutationRelaySystem _mutationRelay = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityQuery<EquippedGunUseRestrictionComponent> _equippedQuery = default!;
    [Dependency] private EntityQuery<GunUseRestrictionComponent> _sourceQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GunUseRestrictionComponent, ShotAttemptedEvent>(OnSourceShotAttempt);
        SubscribeLocalEvent<InventoryComponent, ShotAttemptedEvent>(OnInventoryShotAttempt);
        SubscribeLocalEvent<MutatableComponent, ShotAttemptedEvent>(OnMutatableShotAttempt);
    }

    /// <summary>
    /// Registers a dynamic actor rule without replacing a prototype rule or another source's rule.
    /// Use a unique source-owned ID. Treat the rule as immutable after registering it.
    /// </summary>
    public bool TryAddRule(EntityUid actor, string ruleId, GunUseRestrictionRule rule)
    {
        if (string.IsNullOrWhiteSpace(ruleId) || TerminatingOrDeleted(actor))
            return false;

        var component = EnsureComp<GunUseRestrictionComponent>(actor);
        if (!component.Rules.TryAdd(ruleId, rule))
            return false;

        Dirty(actor, component);
        return true;
    }

    /// <summary>
    /// Removes only the caller's named actor rule, retaining the component and other sources.
    /// </summary>
    public bool RemoveRule(EntityUid actor, string ruleId)
    {
        if (TerminatingOrDeleted(actor) || !TryComp<GunUseRestrictionComponent>(actor, out var component) ||
            !component.Rules.Remove(ruleId))
            return false;

        Dirty(actor, component);
        return true;
    }

    private void OnSourceShotAttempt(Entity<GunUseRestrictionComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled)
            return;

        if (args.User == ent.Owner)
        {
            ApplyRules(ent.Comp.Rules, ref args);
            return;
        }

        // The rule may belong to a relayed active mutation entity rather than the actor itself.
        if (_mutation.IsActiveMutationSource(args.User, ent.Owner))
            ApplyRules(ent.Comp.Rules, ref args);
    }

    private void OnMutatableShotAttempt(Entity<MutatableComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled || args.User != ent.Owner)
            return;

        _mutationRelay.RelayEvent(ent, ref args);
        if (!_net.IsClient || args.Cancelled)
            return;

        // The active mutation IDs are networked even if their source entities have not replicated yet.
        // Static prototype rules allow prediction during that interval; the server always checks the live source.
        var mutations = _mutation.GetActiveMutationEnumerator(ent);
        while (mutations.MoveNext())
        {
            var (id, source) = mutations.Current;
            if (_mutation.GetMutationTarget(source) == ent.Owner && _sourceQuery.HasComp(source))
                continue;

            if (!_prototypes.TryIndex(id, out var prototype) ||
                !prototype.TryComp<GunUseRestrictionComponent>(out var restriction, EntityManager.ComponentFactory))
                continue;

            ApplyRules(restriction.Rules, ref args);
            if (args.Cancelled)
                return;
        }
    }

    private void OnInventoryShotAttempt(Entity<InventoryComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled || args.User != ent.Owner)
            return;

        var slots = _inventory.GetSlotEnumerator(ent.AsNullable(), EquippedSlots);
        while (slots.NextItem(out var item, out var slot))
        {
            if (!_equippedQuery.TryComp(item, out var restriction) || (restriction.Slots & slot.SlotFlags) == 0)
                continue;

            ApplyRules(restriction.Rules, ref args);
            if (args.Cancelled)
                return;
        }
    }

    private void ApplyRules(Dictionary<string, GunUseRestrictionRule> rules, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled)
            return;

        foreach (var rule in rules.Values)
        {
            if (_whitelists.CheckBoth(args.Used.Owner, rule.Blacklist, rule.Whitelist) || !ShouldApplyRule(rule, args.User))
                continue;

            args.Cancel();
            if (!args.Quiet)
                _popup.PopupEntity(Loc.GetString(rule.Message), args.User, args.User);
            return;
        }
    }

    private bool ShouldApplyRule(GunUseRestrictionRule rule, EntityUid shooter)
    {
        if (rule.BypassAlertWhitelist == null && rule.BypassAlertBlacklist == null)
            return true;

        // Unknown station/alert never permits bypassing on the authoritative server. A client with incomplete
        // replication must not prevent the server from receiving a potentially permitted attempt.
        // Resolve the actual grid, not a possibly stale StationTracker on the shooter.
        if (!EntityManager.TransformQuery.TryComp(shooter, out var xform) || xform.GridUid is not { } grid ||
            TerminatingOrDeleted(grid) || _station.GetOwningStation(grid) is not { } station ||
            !_alerts.TryGetLevel(station, out var level))
            return _net.IsServer;

        return rule.BypassAlertBlacklist?.Contains(level.Value) == true ||
               rule.BypassAlertWhitelist?.Contains(level.Value) == false;
    }
}

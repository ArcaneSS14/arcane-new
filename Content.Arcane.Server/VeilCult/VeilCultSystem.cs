using System.Linq;
using Content.Server.Audio;
using Content.Server.GameTicking.Rules;
using Content.Shared.Veil.Cult;
using Content.Shared.Veil.Cult.UI;
using Content.Shared.Veil.Cult.Components;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Humanoid;
using Content.Shared.Administration.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.Mindshield.Components;
using Content.Shared.Lathe;
using Content.Shared.Mobs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using Content.Shared.Bible.Components;
using Content.Shared.Pinpointer;
using Content.Server.Pinpointer;


namespace Content.Server.Veil.Cult;

public sealed partial class VeilCultSystem : SharedVeilCultSystem
{
    private static readonly TimeSpan SoundTransitionBuffer = TimeSpan.FromMilliseconds(100);
    private static readonly EntProtoId ChargedBrassSix = "SheetChargedBrass6";
    private static readonly EntProtoId SoulVessel = "VeilCultSoulVessel";
    private static readonly EntProtoId VeilCultPortal = "VeilCultPortal";
    private static readonly EntProtoId RatvarSpawn = "MobRatvarVeilCultSpawn";

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private VeilCultRuleSystem _veilCult = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ServerGlobalSoundSystem _sound = default!;
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedInteractionSystem _cultInteraction = default!;
    [Dependency] private RejuvenateSystem _rejuvenate = default!;
    [Dependency] private NavMapSystem _navMap = default!;

    public override void Initialize()
    {
        base.Initialize();

        InitializeVeilAbilities();
        InitializeEnchantments();
        InitializeApcCog();

        SubscribeLocalEvent<VeilCultistComponent, ShotAttemptedEvent>(OnShotAttempted);
        SubscribeLocalEvent<VeilCultistHandsComponent, ExaminedEvent>(OnCultistHandsExamined);
        SubscribeLocalEvent<VeilCultBeaconComponent, MapInitEvent>(OnInit);

        SubscribeLocalEvent<VeilCultAltarComponent, VeilAltarSelectEnergyMessage>(OnSelectEnergy);
        SubscribeLocalEvent<VeilCultAltarComponent, VeilAltarSelectOfferMessage>(OnSelectOffer);
        SubscribeLocalEvent<VeilCultAltarComponent, ActivateInWorldEvent>(UseVeilAltar);
        SubscribeLocalEvent<VeilCultLatheComponent, ActivateInWorldEvent>(UseVeilLathe);

        SubscribeLocalEvent<VeilCultBeaconComponent, AnchorAttemptEvent>(OnAnchor);

        SubscribeLocalEvent<VeilCultistComponent, StrangeShardDoAfterEvent>(DoAfterInteractShardCultist);
        SubscribeLocalEvent<VeilCultAltarComponent, StrangeShardDoAfterEvent>(DoAfterInteractShardAltar);
        SubscribeLocalEvent<VeilCultConstructComponent, MobStateChangedEvent>(OnConstructMobStateChange);
        SubscribeLocalEvent<SoulVesselComponent, AfterInteractEvent>(OnSoulVesselInserted);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var beaconQuery = EntityQueryEnumerator<VeilCultBeaconComponent, TransformComponent>();
        while (beaconQuery.MoveNext(out var beacon, out var beaconComponent, out var transform))
        {
            if (beaconComponent.NextTimeTick <= 0 && transform.Anchored)
            {
                beaconComponent.NextTimeTick = 5;
                var nearbyCultists = _entityLookup.GetEntitiesInRange<VeilCultistComponent>(transform.Coordinates, 6f)
                    .Where(cultist => !_mobState.IsDead(cultist))
                    .ToList();

                var nearbyConstruct = _entityLookup.GetEntitiesInRange<VeilCultConstructComponent>(transform.Coordinates, 6f)
                    .Where(cultist => !_mobState.IsDead(cultist))
                    .ToList();

                foreach (var target in nearbyCultists)
                {
                    var heal = new DamageSpecifier { DamageDict = { { "Blunt", -5 }, { "Slash", -5 }, { "Piercing", -10 }, { "Heat", -10 } } };
                    _damage.TryChangeDamage(target.Owner, heal, true);

                }

                foreach (var target in nearbyConstruct)
                {
                    var heal = new DamageSpecifier { DamageDict = { { "Blunt", -5 }, { "Slash", -5 }, { "Piercing", -10 }, { "Heat", -10 } } };
                    _damage.TryChangeDamage(target.Owner, heal, true);


                    if (TryComp<TimedDespawnComponent>(target, out var despawn))
                        despawn.Lifetime += 25;
                }

                var cult = _veilCult.GetActiveRule();
                if (cult != null && cult.Station != null && Transform(beacon).GridUid == cult.Station.Value)
                {
                    cult.EnergyCount += 25;
                }
            }

            beaconComponent.NextTimeTick -= frameTime;
        }

        var cogQuery = EntityQueryEnumerator<InteractionCogInfectedComponent>();
        while (cogQuery.MoveNext(out var cog, out var cogComponent))
        {
            if (cogComponent.NextTimeTick <= 0)
            {
                cogComponent.NextTimeTick = 5;
                if (TryComp<BatteryComponent>(cog, out var battery))
                {
                    if (_battery.TryUseCharge((cog, battery), cogComponent.PowerRate))
                    {
                        var cult = _veilCult.GetActiveRule();
                        if (cult != null)
                        {
                            cult.EnergyCount += 10;
                        }
                        if (cogComponent.NextSoundTick <= 0)
                        {
                            cogComponent.NextSoundTick = 30;
                            _audio.PlayPvs(_audio.ResolveSound(cogComponent.Sound), cog);
                        }
                    }
                }
            }

            cogComponent.NextTimeTick -= frameTime;
            cogComponent.NextSoundTick -= frameTime;
        }

    }

    private void OnShotAttempted(Entity<VeilCultistComponent> ent, ref ShotAttemptedEvent args)
    {
        if (HasComp<CultAllowedGunComponent>(args.Used))
            return;

        _popup.PopupEntity(Loc.GetString("gun-disabled"), ent, ent);
        args.Cancel();
    }

    private void OnAnchor(EntityUid uid, VeilCultBeaconComponent component, AnchorAttemptEvent args)
    {
        var beacons = _entityLookup.GetEntitiesInRange<VeilCultBeaconComponent>(Transform(uid).Coordinates, 10f);

        if (beacons.Count > 1)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-beacons-in-range"), uid, PopupType.Medium);
            if (args.Cancelled)
                return;

            args.Cancel();
        }
    }

    private void OnCultistHandsExamined(EntityUid uid, VeilCultistHandsComponent component, ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (TryComp<InventoryComponent>(uid, out var inventory))
        {
            if (!_inventory.TryGetSlotEntity(uid, "gloves", out _, inventory))
                args.PushMarkup(Loc.GetString("veil-cultist-hands-glow-examined"));
        }
    }

    private void OnInit(EntityUid uid, VeilCultBeaconComponent component, MapInitEvent args)
    {
        var beacons = _entityLookup.GetEntitiesInRange<VeilCultBeaconComponent>(
            Transform(uid).Coordinates, 10f);

        if (beacons.Count > 1)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-beacons-in-range"), uid, PopupType.Medium);
            Spawn(ChargedBrassSix, Transform(uid).Coordinates);
            QueueDel(uid);
        }

        component.AssignedName = Loc.GetString("veil-cult-unknown-beacon");
    }

    private void UseVeilAltar(EntityUid uid, VeilCultAltarComponent component, ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<VeilCultistComponent>(args.User) && !HasComp<VeilCultConstructComponent>(args.User))
            return;

        _ui.OpenUi(uid, VeilAltarUiKey.Key, args.User);
        args.Handled = true;
    }

    private void OnSelectOffer(EntityUid uid, VeilCultAltarComponent component, VeilAltarSelectOfferMessage args)
    {
        if (!CanUseAltar(uid, args.Actor))
            return;

        if (_veilCult.GetActiveRule() == null)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-offer-no-active-rule"), args.Actor, args.Actor, PopupType.Medium);
            return;
        }

        _audio.PlayPvs(component.Sound, uid);
        var actor = args.Actor;
        Timer.Spawn(TimeSpan.FromSeconds(2), () =>
        {
            if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(actor))
                return;

            if (!CanUseAltar(uid, actor))
            {
                _popup.PopupEntity(Loc.GetString("veil-cult-offer-interrupted"), actor, actor, PopupType.Medium);
                return;
            }

            var cult = _veilCult.GetActiveRule();
            if (cult == null)
            {
                _popup.PopupEntity(Loc.GetString("veil-cult-offer-no-active-rule"), actor, actor, PopupType.Medium);
                return;
            }

            var targets = _entityLookup.GetEntitiesInRange<HumanoidProfileComponent>(Transform(uid).Coordinates, 1f);
            var offered = false;
            foreach (var target in targets)
            {
                if (HasComp<VeilCultistComponent>(target) || HasComp<VeilCultConstructComponent>(target))
                    continue;

                if (HasComp<AbsorbedByVeilComponent>(target))
                    continue;

                if (IsMindshielded(target) || HasComp<BibleUserComponent>(target))
                {
                    if (_mobState.IsDead(target))
                    {
                        if (TryComp<MindContainerComponent>(target, out var mindContainer) && mindContainer.Mind != null)
                        {
                            var soulStone = Spawn(SoulVessel, Transform(target).Coordinates);
                            _mind.TransferTo(mindContainer.Mind.Value, soulStone);
                            EnsureComp<AbsorbedByVeilComponent>(target);
                        }
                        else continue;
                    }
                    else continue;
                }
                else
                {
                    if (!TryComp<MindContainerComponent>(target, out var mindContainer) || mindContainer.Mind == null)
                        continue;

                    EnsureComp<AutoVeilCultistComponent>(target);
                    _rejuvenate.PerformRejuvenate(target);
                    EnsureComp<AbsorbedByVeilComponent>(target);
                }

                cult.EnergyCount += 100;
                offered = true;
                break;
            }

            var message = offered ? "veil-cult-offer-accepted" : "veil-cult-offer-no-target";
            _popup.PopupEntity(Loc.GetString(message), actor, actor, PopupType.Medium);
        });
    }

    private void OnSelectEnergy(EntityUid uid, VeilCultAltarComponent component, VeilAltarSelectEnergyMessage args)
    {
        if (!CanUseAltar(uid, args.Actor))
            return;

        var cult = _veilCult.GetActiveRule();
        if (cult != null)
            _popup.PopupEntity(Loc.GetString("veil-cult-energy-amount", ("energy", cult.EnergyCount)), uid, PopupType.Medium);
    }

    private bool CanUseAltar(EntityUid altar, EntityUid user)
    {
        return (HasComp<VeilCultistComponent>(user) || HasComp<VeilCultConstructComponent>(user)) &&
               _cultInteraction.InRangeUnobstructed(user, altar);
    }

    private void UseVeilLathe(EntityUid uid, VeilCultLatheComponent component, ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<VeilCultistComponent>(args.User) && !HasComp<VeilCultConstructComponent>(args.User))
            return;

        _ui.OpenUi(uid, LatheUiKey.Key, args.User);
        args.Handled = true;
    }

    private void DoAfterInteractShardAltar(EntityUid uid, VeilCultAltarComponent component, StrangeShardDoAfterEvent args)
    {
        if (args.Cancelled)
            return;

        var cult = _veilCult.GetActiveRule();
        if (cult == null || args.Target == null || args.Used == null)
            return;

        if (!HasComp<VeilCultistComponent>(args.User) ||
            !CanUseAltar(args.Target.Value, args.User) ||
            !_hands.IsHolding(args.User, args.Used.Value))
            return;

        if (cult.RitualGoing)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-ritual-going"), uid, PopupType.Medium);
            return;
        }

        if (!cult.SecondTriggered)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-too-weak"), uid, PopupType.Medium);
            return;
        }

        if (!_veilCult.CheckObjectives())
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-objectives-not-complete"), args.User, args.User, PopupType.LargeCaution);
            return;
        }

        var walls = _entityLookup.GetEntitiesInRange(uid, 3f, LookupFlags.Static);
        if (walls.Count > 1)
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-walls"), uid, PopupType.Medium);
            return;
        }

        if (!_veilCult.TryUseEnergy(500))
        {
            _popup.PopupEntity(Loc.GetString("veil-cult-not-enough-energy"), uid, PopupType.Medium);
            return;
        }

        AnnounceRitualActivation(uid);
        var portal = Spawn(VeilCultPortal, Transform(uid).Coordinates);
        cult.RitualGoing = true;
        RaiseLocalEvent(new VeilRitualConductedEvent());
        StartRatvarSequence(portal, cult.Owner);
        QueueDel(args.Used.Value);
    }

    private void AnnounceRitualActivation(EntityUid uid)
    {
        var xform = Transform(uid);
        var msg = Loc.GetString("veil-ritual-activate-warning",
            ("location", FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString((uid, xform)))));
        _chat.DispatchGlobalAnnouncement(msg, playSound: true, colorOverride: Color.Red);
    }

    private void StartRatvarSequence(EntityUid portal, EntityUid ritualRule)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (!TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        if (component.SequenceStarted)
            return;

        component.SequenceStarted = true;
        var announcementSound = _audio.ResolveSound(Content.Shared.Chat.SharedChatSystem.DefaultAnnouncementSound);
        Timer.Spawn(_audio.GetAudioLength(announcementSound) + SoundTransitionBuffer,
            () => PlayFirstReveal(portal, ritualRule));
    }

    private void PlayFirstReveal(EntityUid portal, EntityUid ritualRule)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (!TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        PlaySequenceSound(portal, ritualRule, component.RevealSound, PlayRitualMusic);
    }

    private void PlayRitualMusic(EntityUid portal, EntityUid ritualRule)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (!TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        PlaySequenceSound(portal, ritualRule, component.RitualMusic, PlaySecondReveal);
    }

    private void PlaySecondReveal(EntityUid portal, EntityUid ritualRule)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (!TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        PlaySequenceSound(portal, ritualRule, component.RevealSound, PlayRatvarRises);
    }

    private void PlayRatvarRises(EntityUid portal, EntityUid ritualRule)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (!TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        PlaySequenceSound(portal, ritualRule, component.RisesSound, SpawnGod);
    }

    private void PlaySequenceSound(
        EntityUid portal,
        EntityUid ritualRule,
        SoundSpecifier sound,
        Action<EntityUid, EntityUid> next)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (TerminatingOrDeleted(portal) ||
            !TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        if (!component.SequenceStarted || component.GodSpawned)
            return;

        var resolvedSound = _audio.ResolveSound(sound);
        _audio.PlayGlobal(resolvedSound, Robust.Shared.Player.Filter.Broadcast(), true);
        Timer.Spawn(_audio.GetAudioLength(resolvedSound) + SoundTransitionBuffer, () =>
        {
            if (!IsRitualCurrent(ritualRule))
                return;

            if (TerminatingOrDeleted(portal) ||
                !TryComp<VeilCultPortalComponent>(portal, out var current))
            {
                FailRitual(ritualRule);
                return;
            }

            if (!current.SequenceStarted || current.GodSpawned)
                return;

            next(portal, ritualRule);
        });
    }

    private void NotifyRitualFailed()
    {
        var cultists = EntityQueryEnumerator<VeilCultistComponent>();
        while (cultists.MoveNext(out var cultist, out _))
        {
            _popup.PopupEntity(Loc.GetString("ritual-failed"), cultist, cultist, PopupType.LargeCaution);
        }
    }

    private bool IsRitualCurrent(EntityUid ritualRule)
    {
        var cult = _veilCult.GetActiveRule();
        return cult != null && cult.Owner == ritualRule && cult.RitualGoing;
    }

    private void FailRitual(EntityUid ritualRule)
    {
        var cult = _veilCult.GetActiveRule();
        if (cult == null || cult.Owner != ritualRule || !cult.RitualGoing)
            return;

        NotifyRitualFailed();
        cult.RitualGoing = false;
    }

    private void SpawnGod(EntityUid portal, EntityUid ritualRule)
    {
        if (!IsRitualCurrent(ritualRule))
            return;

        if (TerminatingOrDeleted(portal) ||
            !TryComp<VeilCultPortalComponent>(portal, out var component))
        {
            FailRitual(ritualRule);
            return;
        }

        if (!component.SequenceStarted || component.GodSpawned)
            return;

        component.GodSpawned = true;
        Spawn(RatvarSpawn, Transform(portal).Coordinates);
        RaiseLocalEvent(new VeilGodCalledEvent());
    }

    private void DoAfterInteractShardCultist(EntityUid uid, VeilCultistComponent component, StrangeShardDoAfterEvent args)
    {
        if (args.Cancelled)
            return;

        if (!HasComp<VeilCultistComponent>(uid) || !HasComp<HumanoidProfileComponent>(uid) ||
            !_mobState.IsDead(uid) || args.Used == null ||
            !_hands.IsHolding(args.User, args.Used.Value) ||
            !_cultInteraction.InRangeUnobstructed(args.User, uid))
            return;

        if (!HasComp<VeilCultistComponent>(args.User))
            return;

        _rejuvenate.PerformRejuvenate(uid);
        QueueDel(args.Used.Value);
    }

    private void OnSoulVesselInserted(EntityUid uid, SoulVesselComponent comp, AfterInteractEvent args)
    {
        if (!args.CanReach)
            return;

        if (_mind.TryGetMind(uid, out var mindId, out var mindComp))
        {
            if (args.Target is { } target && TryComp<MindContainerComponent>(target, out var mindContainer) && !mindContainer.HasMind)
            {
                if (HasComp<CogscarabComponent>(target) || HasComp<BorgChassisComponent>(target))
                    return;

                _mind.TransferTo(mindId, target, ghostCheckOverride: true, createGhost: true, mind: mindComp);
                QueueDel(uid);
            }
        }
    }

    private void OnConstructMobStateChange(EntityUid uid, VeilCultConstructComponent comp, MobStateChangedEvent args)
    {
        if (_mobState.IsDead(uid) && !HasComp<CogscarabComponent>(uid))
        {
            if (TryComp<MindContainerComponent>(uid, out var mindContainer) && mindContainer.Mind != null)
            {
                var soulStone = Spawn(SoulVessel, Transform(uid).Coordinates);
                _mind.TransferTo(mindContainer.Mind.Value, soulStone);
            }
        }
    }

    private bool IsMindshielded(EntityUid target)
    {
        return TryComp<MindShieldStatusComponent>(target, out var shield)
            && shield.IsMindshielded; // changelings or fake shields
    }
}

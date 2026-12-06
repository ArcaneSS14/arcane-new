// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Text;
using Content.Goobstation.Shared.Supermatter;
using Content.Goobstation.Shared.Supermatter.Components;
using Content.Goobstation.Shared.Supermatter.Systems;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Audio;
using Content.Server.Chat.Systems;
using Content.Server.DoAfter;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Lightning;
using Content.Server.Popups;
using Content.Shared.Administration.Logs;
using Content.Shared.AlertLevel;
using Content.Shared.Atmos;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Radiation.Systems;
using Content.Shared.Station.Systems;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;

namespace Content.Goobstation.Server.Supermatter.Systems;

// TODO: predict ashing examine etc
public sealed partial class SupermatterSystem : SharedSupermatterSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private AmbientSoundSystem _ambient = default!;
    [Dependency] private LightningSystem _lightning = default!;
    [Dependency] private AlertLevelSystem _alert = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private SharedRadiationSystem _radiation = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TagSystem _tags = default!; // Arcane
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobQuery = default!;
    [Dependency] private EntityQuery<ProjectileComponent> _projQuery = default!;
    [Dependency] private EntityQuery<SupermatterFoodComponent> _foodQuery = default!;
    [Dependency] private EntityQuery<SupermatterImmuneComponent> _immuneQuery = default!;

    private static readonly EntProtoId Ash = "Ash";
    private static readonly ProtoId<AlertLevelPrototype> DeltaAlert = "DeltaDelam";
    private static readonly ProtoId<AlertLevelPrototype> YellowAlert = "Yellow";
    private static readonly ProtoId<ToolQualityPrototype> Slicing = "Slicing";

    // Arcane-Start: share gas coefficients instead of building dictionaries per crystal.
    private static readonly (Gas Gas, float TransmitModifier, float HeatPenalty, float PowerMixRatio)[] GasProperties =
    [
        (Gas.Oxygen, 1.5f, 1f, 1f),
        (Gas.Nitrogen, 0f, -1.5f, -1f),
        (Gas.CarbonDioxide, 0f, 0.1f, 1f),
        (Gas.Plasma, 4f, 15f, 1f),
        (Gas.Tritium, 30f, 10f, 1f),
        (Gas.WaterVapor, 2f, 12f, 1f),
        (Gas.Frezon, 3f, -10f, -1f),
        (Gas.Ammonia, 0f, .5f, 1f),
        (Gas.NitrousOxide, 0f, -5f, -1f),
        (Gas.BZ, 0f, 5f, 1f),
        (Gas.Healium, 2.4f, 4f, 1f),
        (Gas.Pluoxium, 0f, -2.5f, -1f),
        (Gas.Fungalin, 2f, 3.5f, 0.6f),
    ];
    // Arcane-End

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SupermatterComponent>();
        while (query.MoveNext(out var uid, out var sm))
        {
            if (!sm.Activated)
                continue;

            // TODO: timespan bruh
            sm.UpdateAccumulator += frameTime;
            if (sm.UpdateAccumulator >= sm.UpdateTimer)
            {
                sm.UpdateAccumulator -= sm.UpdateTimer;
                Cycle(uid, sm);
            }
        }
    }

    public void Cycle(EntityUid uid, SupermatterComponent sm)
    {
        // Arcane-Start
        var starting = new SupermatterCycleStartingEvent();
        RaiseLocalEvent(uid, ref starting);
        // Arcane-End

        sm.ZapAccumulator++;
        sm.YellAccumulator++;

        var hasGasSample = ProcessAtmos(uid, sm); // Arcane-Edit: Track whether the cycle sampled gas
        HandleDamage(uid, sm);

        // Arcane-Edit-Start
        if ((sm.Damage >= sm.DelaminationPoint || sm.Delamming) && HandleDelamination(uid, sm))
            return;
        // Arcane-Edit-End

        HandleSoundLoop(uid, sm);

        if (sm.ZapAccumulator >= sm.ZapTimer)
        {
            sm.ZapAccumulator -= sm.ZapTimer;
            SupermatterZap(uid, sm);
        }

        if (sm.YellAccumulator >= sm.YellTimer)
        {
            sm.YellAccumulator -= sm.YellTimer;
            HandleAnnouncements(uid, sm);
        }

        // Arcane-Start
        var cycle = new SupermatterCycleCompletedEvent(hasGasSample);
        RaiseLocalEvent(uid, ref cycle);
        // Arcane-End
    }

    #region Processing

    /// <summary>
    ///     Handle power and radiation output depending on atmospheric things.
    /// </summary>
    private bool ProcessAtmos(EntityUid uid, SupermatterComponent sm) // Arcane-Edit: Report whether gas was sampled
    {
        var mix = _atmosphere.GetContainingMixture(uid, true, true);

        if (mix is not { })
            return false; // Arcane-Edit: No gas sample

        var absorbedGas = mix.Remove(sm.EffectiveGasEfficiency * mix.TotalMoles); // Arcane-Edit: Apply the active surge
        var moles = absorbedGas.TotalMoles;

        if (!(moles > 0f))
            return false; // Arcane-Edit: No gas sample

        // Arcane-Edit-Start: accumulate gas contributions once without per-cycle allocations.
        var powerRatio = 0f;
        var heatModifier = 0f;
        var transmissionBonus = 0f;
        foreach (var (gas, transmit, heat, power) in GasProperties)
        {
            var fraction = absorbedGas.GetMoles(gas) / moles;
            powerRatio += fraction * power;
            heatModifier += fraction * heat;
            transmissionBonus += fraction * transmit;
        }

        var h2OBonus = 1 - absorbedGas.GetMoles(Gas.WaterVapor) / moles * 0.25f;
        var carbonDioxideFraction = absorbedGas.GetMoles(Gas.CarbonDioxide) / moles;
        // Arcane-Edit-End

        powerRatio = Math.Clamp(powerRatio, 0, 1);
        heatModifier = Math.Max(heatModifier, 0.5f);
        transmissionBonus *= h2OBonus;

        // Arcane-Start
        var sample = new SupermatterGasSampleEvent(absorbedGas, moles, heatModifier);
        RaiseLocalEvent(uid, ref sample);
        // Arcane-End

        // Effects the damage heat does to the crystal
        sm.DynamicHeatResistance = 1f;

        // Ramps up or down in increments of 0.02 up to the proportion of co2
        // Given infinite time, powerloss_dynamic_scaling = co2comp
        // Some value between 0 and 1
        if (moles > sm.PowerlossInhibitionMoleThreshold && carbonDioxideFraction > sm.PowerlossInhibitionGasThreshold)
        {
            var co2powerloss = Math.Clamp(carbonDioxideFraction - sm.PowerlossDynamicScaling, -0.02f, 0.02f);
            sm.PowerlossDynamicScaling = Math.Clamp(sm.PowerlossDynamicScaling + co2powerloss, 0f, 1f);
        }
        else
        {
            sm.PowerlossDynamicScaling = Math.Clamp(sm.PowerlossDynamicScaling - 0.05f, 0f, 1f);
        }

        // Ranges from 0 to 1(1-(value between 0 and 1 * ranges from 1 to 1.5(mol / 500)))
        // We take the mol count, and scale it to be our inhibitor
        var powerlossInhibitor =
            Math.Clamp(
                1 - sm.PowerlossDynamicScaling *
                Math.Clamp(moles / sm.PowerlossInhibitionMoleBoostThreshold, 1f, 1.5f),
                0f, 1f);

        if (sm.MatterPower != 0) //We base our removed power off one 10th of the matter_power.
        {
            var removedMatter = Math.Max(sm.MatterPower / sm.MatterPowerConversion, 40);
            //Adds at least 40 power
            sm.Power = Math.Max(sm.Power + removedMatter, 0);
            //Removes at least 40 matter power
            sm.MatterPower = Math.Max(sm.MatterPower - removedMatter, 0);
        }

        //based on gas mix, makes the power more based on heat or less effected by heat
        var tempFactor = powerRatio > 0.8 ? 50f : 30f;

        //if there is more pluox and n2 then anything else, we receive no power increase from heat
        sm.Power = Math.Max(absorbedGas.Temperature * tempFactor / Atmospherics.T0C * powerRatio + sm.Power, 0);

        //Radiate stuff
        var transmittedpower = sm.Power * Math.Max(0, 1f + transmissionBonus / 10f);
        _radiation.SetIntensity(uid, transmittedpower * sm.RadiationOutputFactor);
        // Arcane-Start
        sm.ArcaneTransmittedPower = transmittedpower;
        if (sm.ArcaneSurgeActive)
            _radiation.SetTransientIntensity(uid, transmittedpower * sm.EffectiveRadiationOutputFactor);
        // Arcane-End

        //Power * 0.55 * a value between 1 and 0.8
        var energy = sm.Power * sm.ReactionPowerModifier;

        // Keep in mind we are only adding this temperature to (efficiency)% of the one tile the rock
        // is on. An increase of 4*C @ 25% efficiency here results in an increase of 1*C / (#tilesincore) overall.
        // Power * 0.55 * (some value between 1.5 and 23) / 5
        absorbedGas.Temperature += energy * heatModifier * sm.ThermalReleaseModifier;
        absorbedGas.Temperature = Math.Max(0,
            Math.Min(absorbedGas.Temperature, sm.HeatThreshold * heatModifier));

        // Assmos - /tg/ gases
        // Checks for carbon dioxide and spits out pluoxium if both CO2 and oxygen are present.
        if (mix.GetMoles(Gas.CarbonDioxide) > 0.01f)
        {
            var co2PP = absorbedGas.Pressure * ((mix.GetMoles(Gas.CarbonDioxide) / mix.TotalMoles) * 100);
            var co2Ratio = Math.Clamp(0.5f * (co2PP - (101.325f*0.01f)) / (co2PP + (101.325f*0.25f)), 0, 1);
            var consumedCO2 = absorbedGas.GetMoles(Gas.CarbonDioxide) * co2Ratio;
            consumedCO2 = Math.Min(consumedCO2, Math.Min(absorbedGas.GetMoles(Gas.Oxygen), absorbedGas.GetMoles(Gas.CarbonDioxide)));

            if (consumedCO2 > 0)
            {
                absorbedGas.AdjustMoles(Gas.CarbonDioxide, -consumedCO2);
                absorbedGas.AdjustMoles(Gas.Oxygen, -consumedCO2);
                absorbedGas.AdjustMoles(Gas.Pluoxium, consumedCO2);
            }
        }
        // Assmos - /tg/ gases end

        // Release the waste
        absorbedGas.AdjustMoles(Gas.Plasma, Math.Max(energy * heatModifier * sm.PlasmaReleaseModifier, 0f));
        absorbedGas.AdjustMoles(Gas.Oxygen, Math.Max((energy + absorbedGas.Temperature * heatModifier - Atmospherics.T0C) * sm.OxygenReleaseEfficiencyModifier, 0f));

        _atmosphere.Merge(mix, absorbedGas);

        var powerReduction = (float) Math.Pow(sm.Power / 500, 3);

        // After this point power is lowered
        // This wraps around to the begining of the function
        sm.Power = Math.Max(sm.Power - Math.Min(powerReduction * powerlossInhibitor, sm.Power * 0.83f * powerlossInhibitor), 0f);
        return true; // Arcane
    }

    /// <summary>
    ///     Shoot lightning bolts depensing on accumulated power.
    /// </summary>
    private void SupermatterZap(EntityUid uid, SupermatterComponent sm)
    {
        // Divide power by it's threshold to get a value from 0 to 1, then multiply by the amount of possible lightnings
        // Makes it pretty obvious that if SM is shooting out red lightnings something is wrong.
        // And if it shoots too weak lightnings it means that it's underfed. Feed the SM :godo:
        var zapPower = sm.Power / sm.PowerPenaltyThreshold * sm.LightningPrototypes.Length;
        var zapPowerNorm = (int) Math.Clamp(zapPower, 0, sm.LightningPrototypes.Length - 1);
        _lightning.ShootRandomLightnings(uid, 3.5f, sm.Power > sm.PowerPenaltyThreshold ? 3 : 1, sm.LightningPrototypes[zapPowerNorm]);
    }

    /// <summary>
    ///     Handles environmental damage.
    /// </summary>
    private void HandleDamage(EntityUid uid, SupermatterComponent sm)
    {
        var xform = Transform(uid);
        var indices = _xform.GetGridOrMapTilePosition(uid, xform);

        sm.DamageArchived = sm.Damage;

        var mix = _atmosphere.GetContainingMixture(uid, true, true);

        // We're in space or there is no gas to process
        if (!xform.GridUid.HasValue || mix is not { } || mix.TotalMoles == 0f)
        {
            sm.Damage += Math.Max(sm.Power / 1000 * sm.DamageIncreaseMultiplier, 0.1f);
            return;
        }

        var moles = sm.EffectiveGasEfficiency * mix.TotalMoles; // Arcane-Edit: measure damage without removing and returning an unchanged sample

        var totalDamage = sm.Damage; // Arcane-Edit: 0f > accumulate current damage

        var tempThreshold = Atmospherics.T0C + sm.HeatPenaltyThreshold;

        // Temperature start to have a positive effect on damage after 350
        var tempDamage = Math.Max(Math.Clamp(moles / 200f, .5f, 1f) * mix.Temperature - tempThreshold * sm.DynamicHeatResistance, 0f) * sm.MoleHeatThreshold / 150f * sm.DamageIncreaseMultiplier;
        totalDamage += tempDamage;

        // Power only starts affecting damage when it is above 5000
        var powerDamage = Math.Max(sm.Power - sm.PowerPenaltyThreshold, 0f) / 500f * sm.DamageIncreaseMultiplier;
        totalDamage += powerDamage;

        // Molar count only starts affecting damage when it is above 1800
        var moleDamage = Math.Max(moles - sm.MolePenaltyThreshold, 0) / 80 * sm.DamageIncreaseMultiplier;
        totalDamage += moleDamage;

        // Healing damage
        if (moles < sm.MolePenaltyThreshold)
        {
            // left there a very small float value so that it doesn't eventually divide by 0.
            var healHeatDamage = Math.Min(mix.Temperature - tempThreshold, 0.001f) / 150;
            totalDamage += healHeatDamage;
        }

        // Check for space tiles next to SM
        // TODO: change moles out for checking if adjacent tiles exist
        var enumerator = _atmosphere.GetAdjacentTileMixtures(xform.GridUid.Value, indices, false, false);
        while (enumerator.MoveNext(out var ind))
        {
            if (ind.TotalMoles != 0)
                continue;

            var integrity = GetIntegrity(sm);

            // this is some magic number shit
            var factor = integrity switch
            {
                < 10 => 0.0005f,
                < 25 => 0.0009f,
                < 45 => 0.005f,
                < 75 => 0.002f,
                _ => 0f
            };

            totalDamage += Math.Clamp(sm.Power * factor * sm.DamageIncreaseMultiplier, 0, sm.MaxSpaceExposureDamage);

            break;
        }

        sm.Damage = Math.Max(Math.Min(sm.DamageArchived + sm.DamageHardcap * sm.DelaminationPoint, totalDamage), 0f); // Arcane-Edit: Clamp damage at zero
    }

    /// <summary>
    ///     Handles announcements.
    /// </summary>
    private void HandleAnnouncements(EntityUid uid, SupermatterComponent sm)
    {
        var message = string.Empty;
        var global = false;

        var integrity = GetIntegrity(sm).ToString("0.00");

        // Special cases
        if (sm.Damage < sm.DelaminationPoint && sm.Delamming)
        {
            // Arcane-Edit-Start
            sm.DelamAnnounced = false;
            SupermatterAnnouncement(uid, Loc.GetString("supermatter-delam-cancel", ("integrity", integrity)), global: true);
            return;
            // Arcane-Edit-End
        }
        if (sm.Delamming && !sm.DelamAnnounced)
        {
            var sb = new StringBuilder();
            var loc = string.Empty;
            var alertLevel = YellowAlert;

            switch (sm.CurrentDelamType) // Arcane-Edit: use this crystal's selected outcome
            {
                case DelamType.Explosion:
                default:
                    loc = "supermatter-delam-explosion";
                    break;

                case DelamType.Singulo:
                    loc = "supermatter-delam-overmass";
                    alertLevel = DeltaAlert;
                    break;

                case DelamType.Tesla:
                    loc = "supermatter-delam-tesla";
                    alertLevel = DeltaAlert;
                    break;

                case DelamType.Cascade:
                    loc = "supermatter-delam-cascade";
                    alertLevel = DeltaAlert;
                    break;
            }

            if (_station.GetOwningStation(uid) is { } station)
                _alert.SetLevel(station, alertLevel, force: true);

            sb.AppendLine(Loc.GetString(loc));
            sb.AppendLine(Loc.GetString("supermatter-seconds-before-delam", ("seconds", sm.DelamTimer)));

            message = sb.ToString();
            global = true;
            sm.DelamAnnounced = true;

            SupermatterAnnouncement(uid, message, global);
            return;
        }

        // We are not taking consistent damage. Engis not needed.
        if (sm.Damage <= sm.DamageArchived)
            return;

        if (sm.Damage >= sm.WarningPoint)
        {
            message = Loc.GetString("supermatter-warning", ("integrity", integrity));
            if (sm.Damage >= sm.EmergencyPoint)
            {
                message = Loc.GetString("supermatter-emergency", ("integrity", integrity));
                global = true;
            }
        }
        SupermatterAnnouncement(uid, message, global);
    }

    /// <summary>
    ///     Help the SM announce something.
    /// </summary>
    /// <param name="global">If true, does the station announcement.</param>
    /// <param name="customSender">If true, sends the announcement from Central Command.</param>
    public void SupermatterAnnouncement(EntityUid uid, string message, bool global = false, string? customSender = null)
    {
        if (global)
        {
            var sender = customSender != null ? customSender : Loc.GetString("supermatter-announcer");
            _chat.DispatchStationAnnouncement(uid, message, sender, colorOverride: Color.Yellow);
            return;
        }
        _chat.TrySendInGameICMessage(uid, message, InGameICChatType.Speak, hideChat: false, checkRadioPrefix: true);
    }

    /// <summary>
    ///     Returns the integrity rounded to hundreds, e.g. 100.00%
    /// </summary>
    public float GetIntegrity(SupermatterComponent sm)
    {
        var integrity = sm.Damage / sm.DelaminationPoint;
        integrity = (float) Math.Round(100 - integrity * 100, 2);
        integrity = integrity < 0 ? 0 : integrity;
        return integrity;
    }

    /// <summary>
    ///     Decide on how to delaminate.
    /// </summary>
    public DelamType ChooseDelamType(EntityUid uid, SupermatterComponent sm)
    {
        var mix = _atmosphere.GetContainingMixture(uid, true, true);

        if (mix is { })
        {
            var moles = mix.TotalMoles;

            if (moles >= sm.MolePenaltyThreshold)
                return DelamType.Singulo;
        }

        if (sm.Power >= sm.PowerPenaltyThreshold)
            return DelamType.Tesla;

        // TODO: add resonance cascade when there's crazy conditions, or a destabilizing crystal :godo:

        return DelamType.Explosion;
    }

    /// <summary>
    ///     Handle the end of the station.
    /// </summary>
    private bool HandleDelamination(EntityUid uid, SupermatterComponent sm) // Arcane-Edit: return whether this crystal delaminated
    {
        var xform = Transform(uid);

        if (!sm.Delamming)
        {
            sm.CurrentDelamType = ChooseDelamType(uid, sm); // Arcane: keep the outcome announced at the start
            sm.Delamming = true;
            HandleAnnouncements(uid, sm);
        }
        if (sm.Damage < sm.DelaminationPoint && sm.Delamming)
        {
            // Arcane-Edit-Start
            HandleAnnouncements(uid, sm);
            sm.Delamming = false;
            sm.DelamTimerAccumulator = 0f;
            return false;
            // Arcane-Edit-End
        }

        sm.DelamTimerAccumulator++;

        if (sm.DelamTimer > sm.DelamTimerAccumulator)
            return false;

        RaiseLocalEvent(new Content.Goobstation.Shared.Supermatter.Events.SupermatterDelaminatedEvent(uid)); // Arcane

        switch (sm.CurrentDelamType) // Arcane-Edit: use this crystal's selected outcome
        {
            case DelamType.Explosion:
            default:
                _explosion.TriggerExplosive(uid);
                break;

            case DelamType.Singulo:
                Spawn(sm.SingularityPrototypeId, xform.Coordinates);
                break;

            case DelamType.Tesla:
                Spawn(sm.TeslaPrototypeId, xform.Coordinates);
                break;

            case DelamType.Cascade:
                // TODO: actually implement it with the portals and stuff bruh
                Spawn(sm.TeslaPrototypeId, xform.Coordinates);
                break;
        }

        // Arcane-Start
        QueueDel(uid);
        return true;
        // Arcane-End
    }

    private void HandleSoundLoop(EntityUid uid, SupermatterComponent sm)
    {
        var isAggressive = sm.Damage > sm.WarningPoint;
        var isDelamming = sm.Damage > sm.DelaminationPoint;

        if (!isAggressive && !isDelamming)
        {
            sm.AudioStream = _audio.Stop(sm.AudioStream);
            return;
        }

        var smSound = isDelamming ? SuperMatterSound.Delam : SuperMatterSound.Aggressive;

        if (sm.SmSound == smSound)
            return;

        sm.AudioStream = _audio.Stop(sm.AudioStream);
        sm.SmSound = smSound;
    }

    private void Consume(Entity<SupermatterComponent> ent, EntityUid target)
    {
        var impact = _actorQuery.HasComp(target) ? LogImpact.Extreme : LogImpact.Medium;
        _adminLog.Add(LogType.Supermatter, impact, $"Supermatter {ent.Owner:sm} has consumed {target:target}");
        Spawn(Ash, Transform(target).Coordinates);
        _audio.PlayPvs(ent.Comp.DustSound, ent);
    }

    #endregion

    #region Event Handlers

    [SubscribeLocalEvent]
    private void OnComponentRemove(EntityUid uid, SupermatterComponent component, ComponentRemove args)
    {
        // turn off any ambient if component is removed (ex. entity deleted)
        _ambient.SetAmbience(uid, false);
        component.AudioStream = _audio.Stop(component.AudioStream);
    }

    [SubscribeLocalEvent]
    private void OnMapInit(EntityUid uid, SupermatterComponent component, MapInitEvent args)
    {
        // Set the Sound
        _ambient.SetAmbience(uid, true);

        //Add Air to the initialized SM in the Map so it doesnt delam on default
        var mix = _atmosphere.GetContainingMixture(uid, true, true);
        mix?.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        mix?.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
    }

    [SubscribeLocalEvent]
    private void OnStartCollide(Entity<SupermatterComponent> ent, ref StartCollideEvent args)
    {
        var target = args.OtherEntity;

        // ignore non-hard fixture collisions, or the wrong event target
        // Arcane-Edit-Start: emitter beams are handled once by the projectile hit pipeline.
        if (args.OurEntity != ent.Owner || !args.OtherFixture.Hard || _tags.HasTag(target, ent.Comp.IdTag))
            return;
        // Arcane-Edit-End

        // Stop immune entities from activating the sm.
        if (args.OtherBody.BodyType == BodyType.Static ||
            _immuneQuery.HasComp(target) ||
            _container.IsEntityInContainer(ent.Owner))
            return;

        var isMob = _mobQuery.HasComp(target);
        Activate(ent, target, isMob ? LogImpact.Extreme : LogImpact.High); // Arcane-Edit: share activation with emitter hits

        var added = 1f;
        var isProjectile = _projQuery.TryComp(target, out var projectile);
        if (_foodQuery.TryComp(target, out var food))
            added = food.Energy;
        else if (isProjectile)
            added = (float) projectile!.Damage.GetTotal();

        // Arcane-Edit-Start: mobs don't feed the supermatter
        if (!isMob)
            ent.Comp.Power += added;
        // Arcane-Edit-End

        if (isProjectile)
            Consume(ent, target);

        // Arcane-Start
        var consumed = new SupermatterEntityConsumedEvent(ent.Owner);
        RaiseLocalEvent(target, ref consumed);
        // Arcane-End
        QueueDel(target);
    }

    // Arcane-Start
    [SubscribeLocalEvent]
    private void OnEmitterHit(Entity<SupermatterProjectileComponent> bolt, ref ProjectileHitEvent args)
    {
        if (!TryComp<SupermatterComponent>(args.Target, out var sm) || !_tags.HasTag(bolt.Owner, sm.IdTag) ||
            TerminatingOrDeleted(args.Target) || EntityManager.IsQueuedForDeletion(args.Target) ||
            EntityManager.IsQueuedForDeletion(bolt.Owner) ||
            _immuneQuery.HasComp(bolt.Owner) || _container.IsEntityInContainer(args.Target) ||
            !_projQuery.TryComp(bolt.Owner, out var projectile))
            return;

        var source = args.Shooter is { } shooter && !TerminatingOrDeleted(shooter) ? shooter : bolt.Owner;
        Activate((args.Target, sm), source, LogImpact.High);
        sm.Damage = Math.Max(0f, sm.Damage + bolt.Comp.IntegrityDamage);
        sm.Power = Math.Max(0f, sm.Power + (float) projectile.Damage.GetTotal() + bolt.Comp.EnergyDamage);
        Dirty(args.Target, sm);
        QueueDel(bolt.Owner);
    }

    private void Activate(Entity<SupermatterComponent> crystal, EntityUid source, LogImpact impact)
    {
        if (crystal.Comp.Activated)
            return;

        crystal.Comp.Activated = true;
        _adminLog.Add(LogType.Supermatter, impact, $"{source:actor} activated Supermatter {crystal.Owner:subject}");
        _adminLog.Add(LogType.AdminMessage, LogImpact.Extreme,
            $"SUPERMATTER ACTIVATED BY {Name(source)} AT {Transform(crystal).Coordinates}");
    }
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnHandInteract(Entity<SupermatterComponent> ent, ref InteractHandEvent args)
    {
        var target = args.User;

        if (_immuneQuery.HasComp(target))
            return;

        if (!ent.Comp.Activated)
            ent.Comp.Activated = true;

        // ent.Comp.MatterPower += 200; // Arcane-Edit: mobs don't feed the supermatter

        Consume(ent, target);
    }

    [SubscribeLocalEvent]
    private void OnItemInteract(EntityUid uid, SupermatterComponent sm, ref InteractUsingEvent args)
    {
        if (!_immuneQuery.HasComp(args.User))
            return;

        if (!sm.Activated)
            sm.Activated = true;

        if (sm.SliverRemoved)
        {
            _popup.PopupEntity("It already had a sliver removed...", uid, args.User);
            return;
        }

        if (!_tool.HasQuality(args.Used, Slicing))
            return;

        var dae = new DoAfterArgs(EntityManager, args.User, 30f, new SupermatterDoAfterEvent(), uid, target: uid, used: args.Used)
        {
            BreakOnDamage = true,
            BreakOnHandChange = false,
            BreakOnMove = true,
            BreakOnWeightlessMove = false,
            NeedHand = true,
            RequireCanInteract = true,
        };

        _doAfter.TryStartDoAfter(dae);
    }

    [SubscribeLocalEvent]
    private void OnGetSliver(Entity<SupermatterComponent> ent, ref SupermatterDoAfterEvent args)
    {
        if (args.Cancelled)
            return;

        ent.Comp.SliverRemoved = true;

        // your criminal actions will not go unnoticed
        ent.Comp.Damage += ent.Comp.DelaminationPoint / 10;
        ent.Comp.DamageArchived += ent.Comp.DelaminationPoint / 10;

        var integrity = GetIntegrity(ent.Comp).ToString("0.00");
        SupermatterAnnouncement(ent, Loc.GetString("supermatter-announcement-cc-tamper", ("integrity", integrity)), true, "Central Command");

        Spawn(ent.Comp.SliverPrototypeId, _xform.GetMapCoordinates(args.User));

        if (args.Used is { } used && !_immuneQuery.HasComp(used))
            Consume(ent, used);

        if (ent.Comp.DelamTimer > 30f)
            ent.Comp.DelamTimer -= 10f;
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<SupermatterComponent> ent, ref ExaminedEvent args)
    {
        // get all close and personal to it
        if (args.IsInDetailsRange)
        {
            args.PushMarkup(Loc.GetString("supermatter-examine-integrity", ("integrity", GetIntegrity(ent.Comp).ToString("0.00"))));
        }
    }

    #endregion
}

// Arcane-Start
[ByRefEvent]
public readonly record struct SupermatterEntityConsumedEvent(EntityUid Supermatter);
// Arcane-End

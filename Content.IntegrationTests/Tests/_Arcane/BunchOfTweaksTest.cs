#nullable enable
using System.Linq;
using Content.Arcane.Shared.MartialArts;
using Content.Arcane.Shared.Sprinting;
using Content.Client.Humanoid;
using Content.Goobstation.Common.Weapons.Ranged;
using Content.Goobstation.Shared.EntityEffects.Effects;
using Content.Shared.Body;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Systems;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Power.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Speech;
using Content.Shared.StatusEffectNew;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.VendingMachines;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Content.Trauma.Common.MartialArts;
using Content.Trauma.Shared.ItemToggle;
using Content.Trauma.Shared.MartialArts;
using Content.Trauma.Shared.MartialArts.Components;
using Content.Trauma.Shared.StatusEffects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class BunchOfTweaksTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId MobVulpkanin = "MobVulpkanin";
    private static readonly EntProtoId MobReptilian = "MobReptilian";
    private static readonly EntProtoId MobTajaran = "MobTajaran";
    private static readonly EntProtoId MobShadowkin = "MobShadowkin";

    private static readonly EntProtoId WeaponDisabler = "WeaponDisabler";
    private static readonly EntProtoId WeaponLaserCarbine = "WeaponLaserCarbine";
    private static readonly EntProtoId WeaponShotgunKammerer = "WeaponShotgunKammerer";

    private static readonly EntProtoId Stunbaton = "Stunbaton";
    private static readonly EntProtoId StasisBaton = "StasisBaton";
    private static readonly EntProtoId Stunprod = "Stunprod";
    private static readonly EntProtoId ContractorBaton = "ContractorBaton";
    private static readonly EntProtoId PolymerBaton = "PolymerBaton";
    private static readonly EntProtoId BlueshieldMace = "BlueshieldMace";

    private static readonly EntProtoId MartialArtCapoeira = "MartialArtCapoeira";
    private static readonly EntProtoId PushKickVulnerability = "PushKickVulnerabilityStatusEffect";

    private static readonly ProtoId<VendingMachineInventoryPrototype> SecTechInventory = "SecTechInventory";
    private static readonly ProtoId<LoadoutGroupPrototype> SecurityMelee = "SecurityMelee";
    private static readonly ProtoId<LoadoutPrototype> SecurityMeleePolyBaton = "SecurityMeleePolyBaton";

    private static readonly ProtoId<TagPrototype> StunbatonTag = "Stunbaton";
    private static readonly ProtoId<TagPrototype> VulpEmotesTag = "VulpEmotes";
    private static readonly ProtoId<TagPrototype> ReptilianEmotesTag = "ReptilianEmotes";
    private static readonly ProtoId<TagPrototype> FelinidEmotesTag = "FelinidEmotes";
    private static readonly ProtoId<TagPrototype> ShadowkinEmotesTag = "ShadowkinEmotes";

    private static readonly ProtoId<MarkingsGroupPrototype> GroupHuman = "Human";
    private static readonly ProtoId<MarkingsGroupPrototype> GroupReptilian = "Reptilian";
    private static readonly ProtoId<MarkingsGroupPrototype> GroupArachnid = "Arachnid";
    private static readonly ProtoId<MarkingsGroupPrototype> GroupMoth = "Moth";
    private static readonly ProtoId<MarkingsGroupPrototype> GroupVulpkanin = "Vulpkanin";

    private static readonly ProtoId<MarkingPrototype> FaceBindi = "FaceBindi";
    private static readonly ProtoId<MarkingPrototype> MakeupLips = "MakeupLips";
    private static readonly ProtoId<MarkingPrototype> TattooHiveChest = "TattooHiveChest";
    private static readonly ProtoId<MarkingPrototype> ScarChest = "ScarChest";
    private static readonly ProtoId<MarkingPrototype> LegHeavyTattoosRight = "LegHeavyTattoosRight";
    private static readonly ProtoId<MarkingPrototype> SpiderHair1 = "SpiderHair1";
    private static readonly ProtoId<MarkingPrototype> HumanHairAfro = "HumanHairAfro";
    private static readonly ProtoId<MarkingPrototype> RodentiaHeadBasic = "RodentiaHeadBasic";

    private static readonly ProtoId<MarkingPrototype>[] RestoredResomiMarkings =
    [
        "ResomiFeathersBig",
        "ResomiEars",
        "ResomiFluffyChest",
    ];

    private static readonly ProtoId<MarkingPrototype>[] RestoredMothWings =
    [
        "MothWingsCharred",
        "MothWingsMaple",
        "MothWingsPointy",
        "WingsPyrausta",
    ];

    private static readonly ProtoId<EmotePrototype>[] VulpEmotes =
    [
        "Bark",
        "Snarl",
        "Whine",
        "Howl",
        "Growl",
        "Awoo",
    ];

    private static readonly ProtoId<ComboPrototype> PushKick = "PushKick";
    private static readonly ProtoId<ComboPrototype> CircleKick = "CircleKick";
    private static readonly ProtoId<ComboPrototype> SweepKick = "SweepKick";
    private static readonly ProtoId<ComboPrototype> SpinKick = "SpinKick";

    [Test]
    public async Task SprintSpeedAndSpreadPenaltyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        EntityUid pistol = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            pistol = entMan.SpawnAtPosition(WeaponDisabler, map.GridCoords);
            var rifle = entMan.SpawnAtPosition(WeaponLaserCarbine, map.GridCoords);

            var sprinter = entMan.GetComponent<SprinterComponent>(mob);
            Assert.That(sprinter.SprintSpeedMultiplier, Is.EqualTo(1.45f).Within(1e-4f));

            // Not sprinting: no recoil penalty
            var evIdle = new GetRecoilModifiersEvent(pistol, mob);
            entMan.EventBus.RaiseLocalEvent(mob, ref evIdle);
            Assert.That(evIdle.Modifier, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(evIdle.FlatAngle.Degrees, Is.EqualTo(0.0).Within(1e-4));

            // Active sprint: +30% and +7.5 deg on 1H, +30% and +15 deg on 2H
            sprinter.IsSprinting = true;

            var ev1H = new GetRecoilModifiersEvent(pistol, mob);
            entMan.EventBus.RaiseLocalEvent(mob, ref ev1H);
            Assert.That(ev1H.Modifier, Is.EqualTo(1.3f).Within(1e-4f));
            Assert.That(ev1H.FlatAngle.Degrees, Is.EqualTo(7.5).Within(1e-4));

            var ev2H = new GetRecoilModifiersEvent(rifle, mob);
            entMan.EventBus.RaiseLocalEvent(mob, ref ev2H);
            Assert.That(ev2H.Modifier, Is.EqualTo(1.3f).Within(1e-4f));
            Assert.That(ev2H.FlatAngle.Degrees, Is.EqualTo(15.0).Within(1e-4));

            // Pellet spread uses a separate firing path from ordinary recoil.
            var pellet1H = new GunGetAmmoSpreadEvent(Angle.FromDegrees(2), mob);
            entMan.EventBus.RaiseLocalEvent(pistol, ref pellet1H);
            Assert.That(pellet1H.Spread.Degrees, Is.EqualTo(10.1).Within(1e-4));
            var pellet2H = new GunGetAmmoSpreadEvent(Angle.FromDegrees(2), mob);
            entMan.EventBus.RaiseLocalEvent(rifle, ref pellet2H);
            Assert.That(pellet2H.Spread.Degrees, Is.EqualTo(17.6).Within(1e-4));

            var shotgun = entMan.SpawnAtPosition(WeaponShotgunKammerer, map.GridCoords);
            var chokedPellets = new GunGetAmmoSpreadEvent(Angle.FromDegrees(20), mob);
            entMan.EventBus.RaiseLocalEvent(shotgun, ref chokedPellets);
            Assert.That(chokedPellets.Spread.Degrees, Is.EqualTo(30.6).Within(1e-4),
                "The 0.6 choke must not scale down the flat 15-degree sprint penalty.");

            sprinter.IsSprinting = false;
            var idlePellets = new GunGetAmmoSpreadEvent(Angle.FromDegrees(2), mob);
            entMan.EventBus.RaiseLocalEvent(pistol, ref idlePellets);
            Assert.That(idlePellets.Spread.Degrees, Is.EqualTo(2).Within(1e-4));
        });

        // Deterministic same-tick comparison at MaxAngleModified: proves flat sprint angle is never clamped by MaxAngleModified
        var verifiedRecoilRatio = false;
        for (var tick = 0; tick < 16 && !verifiedRecoilRatio; tick++)
        {
            await server.WaitAssertion(() =>
            {
                var sprinter = entMan.GetComponent<SprinterComponent>(mob);
                var gunSystem = entMan.System<SharedGunSystem>();
                var gunComp = entMan.GetComponent<GunComponent>(pistol);
                var maxDeg = gunComp.MaxAngleModified.Degrees;
                Assert.That(maxDeg, Is.GreaterThan(0.0));

                var sampleTime = gunComp.LastFire;
                sprinter.IsSprinting = false;
                var idleModifiers = new GetRecoilModifiersEvent(pistol, mob);
                entMan.EventBus.RaiseLocalEvent(mob, ref idleModifiers);
                entMan.EventBus.RaiseLocalEvent(pistol, ref idleModifiers);
                Assert.That(idleModifiers.FlatAngle, Is.EqualTo(Angle.Zero));
                gunComp.CurrentAngle = gunComp.MaxAngleModified;
                var idleDeg = gunSystem.GetRecoilAngle(sampleTime, (pistol, gunComp), Angle.Zero, mob).Degrees;

                if (Math.Abs(idleDeg) <= 1e-3)
                    return;

                sprinter.IsSprinting = true;
                gunComp.CurrentAngle = gunComp.MaxAngleModified;
                gunComp.LastFire = sampleTime;
                var sprintDeg = gunSystem.GetRecoilAngle(sampleTime, (pistol, gunComp), Angle.Zero, mob).Degrees;

                // Weapon-class training also modifies recoil, even for an untrained user.
                var idleSpread = maxDeg * idleModifiers.Modifier;
                var expectedRatio = (idleSpread * 1.3 + 7.5) / idleSpread;
                Assert.That(sprintDeg / idleDeg, Is.EqualTo(expectedRatio).Within(1e-3),
                    "Sprint spread multiplier and flat bonus must apply without clamping to MaxAngleModified.");
                verifiedRecoilRatio = true;
            });

            if (!verifiedRecoilRatio)
                await server.WaitRunTicks(1);
        }

        Assert.That(verifiedRecoilRatio, Is.True, "Could not obtain a non-zero predicted recoil sample.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BatonsSpecVerificationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var tagSys = server.System<TagSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // Stunbaton
            var baton = entMan.SpawnAtPosition(Stunbaton, map.GridCoords);
            var batonMelee = entMan.GetComponent<MeleeWeaponComponent>(baton);
            var batonStam = entMan.GetComponent<StaminaDamageOnHitComponent>(baton);
            var batonCharge = entMan.GetComponent<StaminaDamageOnHitRequiresChargeComponent>(baton);
            var batonToggleCharge = entMan.GetComponent<ItemToggleRequiresChargeComponent>(baton);
            var batonDrain = entMan.GetComponent<ItemToggleBatteryDrainComponent>(baton);
            Assert.That(batonMelee.AttackRate, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(batonMelee.Damage.DamageDict["Blunt"].Float(), Is.EqualTo(10f).Within(1e-4f));
            Assert.That(batonMelee.BluntStaminaDamageFactor.Float(), Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(batonStam.Damage, Is.EqualTo(20f).Within(1e-4f));
            Assert.That(batonStam.Overtime, Is.EqualTo(40f).Within(1e-4f));
            Assert.That(batonStam.LightAttackDamageMultiplier, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(batonStam.LightAttackOvertimeDamageMultiplier, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(batonCharge.RequiredCharge, Is.EqualTo(40f).Within(1e-4f));
            Assert.That(batonCharge.LightAttackRequiredCharge, Is.EqualTo(75f).Within(1e-4f));
            Assert.That(batonToggleCharge.RequiredCharge, Is.EqualTo(50f).Within(1e-4f));
            Assert.That(batonDrain.DrawRate, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(entMan.HasComponent<LandAtCursorComponent>(baton), Is.True);
            Assert.That(entMan.HasComponent<StaminaDamageOnCollideComponent>(baton), Is.True);

            // StasisBaton
            var stasis = entMan.SpawnAtPosition(StasisBaton, map.GridCoords);
            var stasisStam = entMan.GetComponent<StaminaDamageOnHitComponent>(stasis);
            var stasisCharge = entMan.GetComponent<StaminaDamageOnHitRequiresChargeComponent>(stasis);
            var stasisDrain = entMan.GetComponent<ItemToggleBatteryDrainComponent>(stasis);
            var stasisRecharger = entMan.GetComponent<BatterySelfRechargerComponent>(stasis);
            Assert.That(stasisStam.Damage, Is.EqualTo(75f).Within(1e-4f));
            Assert.That(stasisStam.Overtime, Is.EqualTo(45f).Within(1e-4f));
            Assert.That(stasisStam.LightAttackDamageMultiplier, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(stasisCharge.RequiredCharge, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(stasisCharge.LightAttackRequiredCharge, Is.EqualTo(20f).Within(1e-4f));
            Assert.That(stasisDrain.DrawRate, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(stasisRecharger.AutoRechargeRate, Is.EqualTo(5f).Within(1e-4f));

            // Stunprod
            var prod = entMan.SpawnAtPosition(Stunprod, map.GridCoords);
            var prodMelee = entMan.GetComponent<MeleeWeaponComponent>(prod);
            var prodStam = entMan.GetComponent<StaminaDamageOnHitComponent>(prod);
            var prodCharge = entMan.GetComponent<StaminaDamageOnHitRequiresChargeComponent>(prod);
            var prodBattery = entMan.GetComponent<BatteryComponent>(prod);
            var prodDrain = entMan.GetComponent<ItemToggleBatteryDrainComponent>(prod);
            var prodExamineText = entMan.GetComponent<MeleeBatteryHitsLeftComponent>(prod).ExamineText;
            Assert.That(prodExamineText.ToString(),
                Is.EqualTo("examine-battery-heavy-hits-left"));
            Assert.That(prodMelee.AttackRate, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(prodBattery.MaxCharge, Is.EqualTo(360f).Within(1e-4f));
            Assert.That(prodStam.Damage, Is.EqualTo(15f).Within(1e-4f));
            Assert.That(prodStam.Overtime, Is.EqualTo(30f).Within(1e-4f));
            Assert.That(prodStam.LightAttackDamageMultiplier, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(prodCharge.RequiredCharge, Is.EqualTo(60f).Within(1e-4f));
            Assert.That(prodCharge.LightAttackRequiredCharge, Is.EqualTo(90f).Within(1e-4f));
            Assert.That(prodDrain.DrawRate, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(entMan.HasComponent<StaminaDamageOnCollideComponent>(prod), Is.True);

            // ContractorBaton
            var contractor = entMan.SpawnAtPosition(ContractorBaton, map.GridCoords);
            Assert.That(entMan.GetComponent<StaminaDamageOnHitComponent>(contractor).Damage, Is.EqualTo(80f).Within(1e-4f));

            // PolymerBaton
            var poly = entMan.SpawnAtPosition(PolymerBaton, map.GridCoords);
            Assert.That(entMan.GetComponent<MeleeWeaponComponent>(poly).Damage.DamageDict["Blunt"].Float(), Is.EqualTo(8f).Within(1e-4f));
            Assert.That(entMan.GetComponent<StaminaDamageOnHitComponent>(poly).Damage, Is.EqualTo(20f).Within(1e-4f));
            Assert.That(entMan.GetComponent<MeleeThrowOnHitComponent>(poly).Distance, Is.EqualTo(2f).Within(1e-4f));

            var secTech = protoMan.Index(SecTechInventory);
            Assert.That(secTech.StartingInventory.ContainsKey(PolymerBaton), Is.True);
            var secMelee = protoMan.Index(SecurityMelee);
            Assert.That(secMelee.Loadouts, Contains.Item(SecurityMeleePolyBaton));

            // BlueshieldMace
            var mace = entMan.SpawnAtPosition(BlueshieldMace, map.GridCoords);
            var maceCharge = entMan.GetComponent<StaminaDamageOnHitRequiresChargeComponent>(mace);
            Assert.That(tagSys.HasTag(mace, StunbatonTag), Is.True);
            Assert.That(maceCharge.RequiredCharge, Is.EqualTo(40f).Within(1e-4f));
            Assert.That(maceCharge.LightAttackRequiredCharge, Is.EqualTo(75f).Within(1e-4f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpeciesMarkingsLimitsAndEmotesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var markingMan = server.ResolveDependency<MarkingManager>();
        var tagSys = server.System<TagSystem>();
        var wlSys = server.System<EntityWhitelistSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // Restored marking limits
            Assert.That(protoMan.Index(GroupHuman).Limits[HumanoidVisualLayers.Chest].Limit, Is.EqualTo(10));
            Assert.That(protoMan.Index(GroupHuman).Limits[HumanoidVisualLayers.HeadSide].Limit, Is.EqualTo(8));
            Assert.That(protoMan.Index(GroupReptilian).Limits[HumanoidVisualLayers.HeadSide].Limit, Is.EqualTo(6));
            Assert.That(protoMan.Index(GroupReptilian).Limits[HumanoidVisualLayers.Chest].Limit, Is.EqualTo(8));
            Assert.That(protoMan.Index(GroupReptilian).Limits[HumanoidVisualLayers.Head].Limit, Is.EqualTo(3));
            Assert.That(protoMan.Index(GroupArachnid).Limits[HumanoidVisualLayers.HeadTop].Limit, Is.EqualTo(6));
            Assert.That(protoMan.Index(GroupMoth).Limits[HumanoidVisualLayers.HeadTop].Limit, Is.EqualTo(6));
            Assert.That(protoMan.Index(GroupVulpkanin).Limits[HumanoidVisualLayers.HeadTop].Limit, Is.EqualTo(3));

            // Felinid human face and body markings
            Assert.That(markingMan.CanBeApplied("Felinid", Sex.Male, protoMan.Index(FaceBindi)), Is.True);
            Assert.That(markingMan.CanBeApplied("Felinid", Sex.Male, protoMan.Index(MakeupLips)), Is.True);
            Assert.That(markingMan.CanBeApplied("Felinid", Sex.Male, protoMan.Index(TattooHiveChest)), Is.True);
            Assert.That(markingMan.CanBeApplied("Felinid", Sex.Male, protoMan.Index(ScarChest)), Is.True);

            // Reptilian, Arachnid, Resomi, Rodentia restored markings
            Assert.That(markingMan.CanBeApplied("Reptilian", Sex.Male, protoMan.Index(LegHeavyTattoosRight)), Is.True);
            Assert.That(markingMan.CanBeApplied("Arachnid", Sex.Male, protoMan.Index(SpiderHair1)), Is.True);
            Assert.That(markingMan.CanBeApplied("Arachnid", Sex.Male, protoMan.Index(HumanHairAfro)), Is.True);
            Assert.That(markingMan.CanBeApplied("Resomi", Sex.Male, protoMan.Index(HumanHairAfro)), Is.True);
            Assert.That(markingMan.CanBeApplied("Rodentia", Sex.Male, protoMan.Index(RodentiaHeadBasic)), Is.True);

            foreach (var markingId in RestoredResomiMarkings)
                Assert.That(markingMan.CanBeApplied("Resomi", Sex.Male, protoMan.Index(markingId)), Is.True);

            foreach (var markingId in RestoredMothWings)
            {
                var marking = protoMan.Index(markingId);
                Assert.That(markingMan.CanBeApplied("Moth", Sex.Male, marking), Is.True);
                Assert.That(marking.BodyPart, Is.EqualTo(HumanoidVisualLayers.Wings));
                Assert.That(marking.ChildMarkingsSuffix, Contains.Item("Behind"));
                ProtoId<MarkingPrototype> behindId = $"{markingId}Behind";
                Assert.That(protoMan.Index(behindId).BodyPart, Is.EqualTo(HumanoidVisualLayers.WingsBehind));
            }

            // Vulpkanin emote wheel access (tag + available)
            var vulp = entMan.SpawnAtPosition(MobVulpkanin, map.GridCoords);
            Assert.That(tagSys.HasTag(vulp, VulpEmotesTag), Is.True);
            foreach (var emoteId in VulpEmotes)
            {
                var emote = protoMan.Index(emoteId);
                Assert.That(wlSys.IsWhitelistPassOrNull(emote.Whitelist, vulp), Is.True, $"Vulpkanin whitelist failed for {emoteId}");
                Assert.That(emote.Available || entMan.GetComponent<SpeechComponent>(vulp).AllowedEmotes.Contains(emoteId), Is.True, $"Vulpkanin emote unavailable: {emoteId}");
            }

            // Reptilian, Tajaran, Shadowkin emote tags
            ProtoId<EmotePrototype> bark = "Bark";
            ProtoId<EmotePrototype> snarl = "Snarl";
            ProtoId<EmotePrototype> whine = "Whine";
            ProtoId<EmotePrototype> howl = "Howl";
            Assert.That(protoMan.Index(bark).ChatTriggers, Contains.Item("гавкает"));
            Assert.That(protoMan.Index(snarl).ChatTriggers, Contains.Item("скалится"));
            Assert.That(protoMan.Index(whine).ChatTriggers, Contains.Item("скулит"));
            Assert.That(protoMan.Index(howl).ChatTriggers, Contains.Item("воет"));

            var lizard = entMan.SpawnAtPosition(MobReptilian, map.GridCoords);
            Assert.That(tagSys.HasTag(lizard, ReptilianEmotesTag), Is.True);

            var tajaran = entMan.SpawnAtPosition(MobTajaran, map.GridCoords);
            Assert.That(tagSys.HasTag(tajaran, FelinidEmotesTag), Is.True);

            var shadowkin = entMan.SpawnAtPosition(MobShadowkin, map.GridCoords);
            Assert.That(tagSys.HasTag(shadowkin, ShadowkinEmotesTag), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CapoeiraSprintInterruptAndPrototypesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var attacker = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var target = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var art = entMan.SpawnAtPosition(MartialArtCapoeira, map.GridCoords);

            Assert.That(entMan.HasComponent<CapoeiraSprintInterruptComponent>(art), Is.True);
            Assert.That(entMan.HasComponent<CapoeiraFlowComponent>(art), Is.True);
            Assert.That(entMan.HasComponent<CapoeiraParryComponent>(art), Is.True);

            // Grab interrupts active sprint without imposing a sprint lockout
            var sprinter = entMan.GetComponent<SprinterComponent>(target);
            sprinter.IsSprinting = true;
            var damageSystem = entMan.System<DamageableSystem>();
            var damageBefore = damageSystem.GetTotalDamage(target);
            var comboEv = new ComboAttackPerformedEvent(attacker, target, attacker, ComboAttackType.Grab);
            entMan.EventBus.RaiseLocalEvent(art, ref comboEv);
            Assert.That(sprinter.IsSprinting, Is.False);
            Assert.That(damageSystem.GetTotalDamage(target), Is.EqualTo(damageBefore));

            // PushKick, CircleKick, SpinKick prototypes load cleanly
            Assert.That(protoMan.HasIndex(PushKick), Is.True);
            Assert.That(protoMan.HasIndex(CircleKick), Is.True);
            Assert.That(protoMan.HasIndex(SweepKick), Is.True);
            Assert.That(protoMan.HasIndex(SpinKick), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CapoeiraSlowdownPowerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var effect = server.ProtoMan.Index(CircleKick).OpponentEffects!.Single(x => x is CapoeiraSlowdown);
            var effects = entMan.System<SharedEntityEffectsSystem>();
            Assert.That(server.ProtoMan.Index(SweepKick).OpponentEffects!.OfType<TakeStaminaDamage>(), Is.Empty);
            Assert.That(server.ProtoMan.Index(SpinKick).OpponentEffects!.OfType<TakeStaminaDamage>(), Is.Empty);
            foreach (var power in new[] { 1f, 3f })
            {
                var target = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
                effects.ApplyEffects(target, [effect], power);
                var refresh = new RefreshMovementSpeedModifiersEvent();
                entMan.EventBus.RaiseLocalEvent(target, refresh);
                Assert.That(refresh.WalkSpeedModifier, Is.EqualTo(1f / power).Within(1e-4f));
                Assert.That(refresh.SprintSpeedModifier, Is.EqualTo(1f / power).Within(1e-4f));
            }

            var vulnerableTarget = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var statuses = entMan.System<StatusEffectsSystem>();
            Assert.That(statuses.TryUpdateStatusEffectDuration(vulnerableTarget, PushKickVulnerability,
                out var status, TimeSpan.FromSeconds(2)), Is.True);
            var vulnerability = entMan.GetComponent<MeleeVulnerabilityStatusEffectComponent>(status!.Value);
            Assert.That(vulnerability.ApplyToUnarmed, Is.True);
            Assert.That(vulnerability.ApplyToArmed, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RestoredEditorChoicesAndBudgetsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var manager = pair.Client.ResolveDependency<MarkingManager>();
            MarkingsViewModel ModelFor(ProtoId<SpeciesPrototype> species)
            {
                var model = new MarkingsViewModel
                {
                    OrganData = manager.GetMarkingData(species),
                    OrganProfileData = manager.GetProfileData(species, Sex.Male, Color.White, Color.White),
                };
                model.ValidateMarkings();
                return model;
            }

            ProtoId<OrganCategoryPrototype> torso = "Torso";
            ProtoId<OrganCategoryPrototype> head = "Head";
            ProtoId<OrganCategoryPrototype> wings = "Wings";
            var vox = ModelFor("Vox");
            Assert.That(vox.TrySelectMarking(torso, HumanoidVisualLayers.Chest, "VoxScarChest"), Is.True);
            Assert.That(vox.TrySelectMarking(torso, HumanoidVisualLayers.Chest, "VoxScarChestBullets"), Is.True);
            Assert.That(vox.SelectedMarkings(torso, HumanoidVisualLayers.Chest), Has.Count.EqualTo(1));

            var lizard = ModelFor("Reptilian");
            Assert.That(lizard.TrySelectMarking(head, HumanoidVisualLayers.Snout, "LizardSnoutRound"), Is.True);
            Assert.That(lizard.TrySelectMarking(head, HumanoidVisualLayers.Snout, "LizardSnoutSharp"), Is.True);
            Assert.That(lizard.SelectedMarkings(head, HumanoidVisualLayers.Snout), Has.Count.EqualTo(1));
            Assert.That(lizard.TrySelectMarking(head, HumanoidVisualLayers.SnoutCover, "ReptilianTongue"), Is.True);

            // Legacy Reptilian profile with snout + tongue stored under Snout migrates tongue to SnoutCover
            var legacyMarkings = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>
            {
                [head] = new()
                {
                    [HumanoidVisualLayers.Snout] =
                    [
                        new Marking("LizardSnoutSharp", [Color.Green]),
                        new Marking("ReptilianTongue", [Color.Red]),
                    ],
                },
            };
            var migrated = HumanoidCharacterAppearance.EnsureValid(
                new HumanoidCharacterAppearance(Color.White, Color.Green, legacyMarkings),
                "Reptilian",
                Sex.Male);
            Assert.That(migrated.Markings[head][HumanoidVisualLayers.Snout].Select(m => m.MarkingId), Is.EqualTo(new[] { "LizardSnoutSharp" }));
            Assert.That(migrated.Markings[head][HumanoidVisualLayers.SnoutCover].Select(m => m.MarkingId), Is.EqualTo(new[] { "ReptilianTongue" }));
            Assert.That(migrated.Markings[head][HumanoidVisualLayers.SnoutCover][0].MarkingColors[0], Is.EqualTo(Color.Red));

            // Tajaran preserves legacy Human voices alongside Felinid defaults
            var protoMan = pair.Client.ResolveDependency<IPrototypeManager>();
            ProtoId<SpeciesPrototype> speciesTajaran = "Tajaran";
            var tajaranSpecies = protoMan.Index(speciesTajaran);
            Assert.That(tajaranSpecies.Voices, Contains.Item("MaleFelinid"));
            Assert.That(tajaranSpecies.Voices, Contains.Item("FemaleFelinid"));
            Assert.That(tajaranSpecies.Voices, Contains.Item("MaleHuman"));
            Assert.That(tajaranSpecies.Voices, Contains.Item("FemaleHuman"));

            var moth = ModelFor("Moth");
            Assert.That(moth.TrySelectMarking(wings, HumanoidVisualLayers.Wings, "MothWingsMaple"), Is.True);
            Assert.That(moth.TrySelectMarking(wings, HumanoidVisualLayers.WingsOverlay, "MothFireflyOverlay"), Is.True);
            Assert.That(moth.SelectedMarkings(wings, HumanoidVisualLayers.Wings), Has.Count.EqualTo(1));
            Assert.That(moth.SelectedMarkings(wings, HumanoidVisualLayers.WingsOverlay), Has.Count.EqualTo(1));
            Assert.That(ModelFor("IPC").TrySelectMarking(wings, HumanoidVisualLayers.Wings, "WingsMinimalistic"), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}

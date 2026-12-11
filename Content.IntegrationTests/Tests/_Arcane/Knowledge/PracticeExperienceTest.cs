using System.Collections.Generic;
using System.Numerics;
using Content.Arcane.Shared.Knowledge;
using Content.Arcane.Shared.MartialArts;
using Content.Goobstation.Common.Weapons.Ranged;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

[TestOf(typeof(PracticeExperienceSystem))]
public sealed class PracticeExperienceTest : GameTest
{
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId BoxingGloves = "ClothingHandsGlovesBoxingRed";
    private static readonly EntProtoId Capoeira = "MartialArtCapoeira";
    private static readonly EntProtoId Shooting = "ShootingKnowledge";
    private static readonly EntProtoId Pistol = "WeaponPistolMk58";
    private static readonly EntProtoId Baton = "Stunbaton";
    private static readonly EntProtoId MeleeWeapon = "MeleeWeaponKnowledge";
    [SidedDependency(Side.Server)] private readonly SharedMeleeWeaponSystem _melee = null!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private readonly ItemToggleSystem _toggles = null!;
    [SidedDependency(Side.Server)] private readonly SharedCombatModeSystem _combat = null!;

    private static readonly EntProtoId Unarmed = SharedMeleeWeaponSystem.MeleeKnowledge;

    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;

    private int Experience(EntityUid user, EntProtoId skill)
        => _knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, skill)!.Value.Comp.Experience;

    private void Learn(EntityUid user, EntProtoId skill, int level = 0)
        => _knowledge.EnsureKnowledge(_knowledge.GetContainer(user)!.Value, skill, level);

    private void Hit(EntityUid user, EntityUid target)
    {
        var ev = new MeleeHitEvent([target], user, user, new DamageSpecifier(), null, EntityCoordinates.Invalid);
        SEntMan.EventBus.RaiseLocalEvent(user, ev, true);
    }

    [Test]
    public async Task HittingALivingTargetTrainsUnarmed()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var target = SSpawn(Human);
            Learn(user, Unarmed);

            Hit(user, user);
            Assert.That(Experience(user, Unarmed), Is.EqualTo(0), "Hitting yourself should not be practice");

            Hit(user, target);
            Assert.That(Experience(user, Unarmed), Is.EqualTo(2));

            SDel(user);
            SDel(target);
        });
    }

    [Test]
    public async Task MeleeDoesNotBoostBatonStaminaAndUnarmedAddsFlatDamage()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            (float BatonDamage, float Punch, float Shove) Strike(int meleeLevel, int punchLevel)
            {
                var user = SSpawn(Human, map.GridCoords);
                var target = SSpawn(Human, new EntityCoordinates(map.GridCoords.EntityId,
                    map.GridCoords.Position + new Vector2(0.75f, 0)));
                var baton = SSpawn(Baton, map.GridCoords);
                Learn(user, MeleeWeapon, meleeLevel);
                Learn(user, Unarmed, punchLevel);
                Assert.That(_hands.TryPickupAnyHand(user, baton), Is.True);
                Assert.That(_toggles.TryActivate(baton, user, predicted: false), Is.True);
                _combat.SetInCombatMode(user, true);

                var punch = (float) _melee.GetDamage(user, user).GetTotal();
                var hit = new MeleeHitEvent([target], user, baton, new DamageSpecifier(), null, map.GridCoords);
                SEntMan.EventBus.RaiseLocalEvent(baton, hit, true);
                var batonDamage = SComp<StaminaComponent>(target).StaminaDamage;
                Assert.That(batonDamage, Is.GreaterThan(0));
                SDel(target);

                target = SSpawn(Human, new EntityCoordinates(map.GridCoords.EntityId,
                    map.GridCoords.Position + new Vector2(0.75f, 0)));
                Assert.That(_melee.AttemptDisarmAttack(user, user, SComp<MeleeWeaponComponent>(user), target), Is.True);
                var shove = SComp<StaminaComponent>(target).StaminaDamage;
                Assert.That(shove, Is.GreaterThan(0));
                SDel(target);
                SDel(user);
                return (batonDamage, punch, shove);
            }

            var untrained = Strike(0, 0);
            var trained = Strike(5, 5);
            Assert.That(trained.BatonDamage, Is.EqualTo(untrained.BatonDamage));
            Assert.That(trained.Punch - untrained.Punch, Is.EqualTo(5f));
            Assert.That(trained.Shove - untrained.Shove, Is.EqualTo(5f));
        });
    }

    [Test]
    public async Task ConfirmedShotTrainsShootingOnly()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var pistol = SSpawn(Pistol);
            Learn(user, Shooting, 2);

            var ev = new AmmoShotUserEvent(pistol, new List<EntityUid>());
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Shooting), Is.Zero);

            ev.FiredProjectiles.Add(SSpawn(null));
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Shooting), Is.EqualTo(2));

            SDel(ev.FiredProjectiles[0]);
            SDel(pistol);
            SDel(user);
        });
    }

    [Test]
    public async Task BoxingGlovesOpenParryOnHitWithoutForwardingMissEffects()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var target = SSpawn(Human);
            var gloves = SSpawn(BoxingGloves);
            var brain = _knowledge.GetContainer(user)!.Value;
            var art = _knowledge.EnsureKnowledge(brain, Capoeira, 0)!.Value;
            _knowledge.ChangeMartialArts(brain, user, art.Owner);

            var hands = SComp<MeleeWeaponComponent>(user);
            var cooldown = hands.NextAttack;
            var miss = new MeleeHitEvent([], user, gloves, new DamageSpecifier(), null, EntityCoordinates.Invalid);
            SEntMan.EventBus.RaiseLocalEvent(gloves, miss, true);
            Assert.That(hands.NextAttack, Is.EqualTo(cooldown), "glove misses must not refund the user's own cooldown");
            Assert.That(SEntMan.HasComponent<CapoeiraParryWindowComponent>(user), Is.False, "a miss cannot open parry");

            var hit = new MeleeHitEvent([target], user, gloves, new DamageSpecifier(), null, EntityCoordinates.Invalid);
            SEntMan.EventBus.RaiseLocalEvent(gloves, hit, true);
            var attempts = SComp<CapoeiraParryWindowComponent>(user).Attempts;
            Assert.That(attempts, Has.Count.EqualTo(1));
            Assert.That(attempts[0].Chance, Is.EqualTo(0.1f));

            SDel(gloves);
            SDel(target);
            SDel(user);
        });
    }

}

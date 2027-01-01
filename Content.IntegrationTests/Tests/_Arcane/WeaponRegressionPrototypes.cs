namespace Content.IntegrationTests.Tests._Arcane;

/// <summary>
/// Controlled ammunition, firing modes, and resistance for mechanism regressions.
/// </summary>
internal static class WeaponRegressionPrototypes
{
    internal const string Rifle = "TestArcaneRegressionRifle";
    internal const string Projectile = "TestArcaneRegressionBullet";
    internal const string EnergyBurst = "TestArcaneRegressionEnergyBurst";
    internal const string MagazineBurst = "TestArcaneRegressionMagazineBurst";
    internal const string ResistantWall = "TestArcaneRegressionWall";
    internal const string ModularGun = "TestArcaneRegressionModularGun";

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestArcaneRegressionBullet
  parent: [BaseBullet]
  components:
  - type: Projectile
    damage:
      types:
        Ballistic: 20

- type: entity
  id: TestArcaneRegressionCartridge
  parent: [CartridgeRifle]
  components:
  - type: CartridgeAmmo
    proto: TestArcaneRegressionBullet

- type: entity
  id: TestArcaneRegressionMagazine
  parent: [MagazineRifle]
  components:
  - type: BallisticAmmoProvider
    proto: TestArcaneRegressionCartridge
    capacity: 8

- type: entity
  id: TestArcaneRegressionRifle
  parent: [WeaponRifleLecter]
  components:
  - type: Gun
    availableModes: [SemiAuto]
    selectedMode: SemiAuto
    fireRate: 5
    projectileSpeed: 30
    minAngle: 0
    maxAngle: 0
    angleIncrease: 0
    soundGunshot: /Audio/Weapons/Guns/Gunshots/smg.ogg
  - type: ItemSlots
    slots:
      gun_magazine:
        startingItem: TestArcaneRegressionMagazine
      gun_chamber:
        startingItem: TestArcaneRegressionCartridge

- type: entity
  id: TestArcaneRegressionMagazineBurst
  parent: [TestArcaneRegressionRifle]
  components:
  - type: Gun
    availableModes: [Burst]
    selectedMode: Burst
    shotsPerBurst: 2
    burstFireRate: 5
    burstCooldown: 0.15

- type: entity
  id: TestArcaneRegressionEnergyBurst
  parent: [WeaponLaserGunAssault]
  components:
  - type: Gun
    availableModes: [Burst]
    selectedMode: Burst
    fireRate: 5
    shotsPerBurst: 2
    burstFireRate: 5
    burstCooldown: 0.15
    projectileSpeed: 30
    soundGunshot: /Audio/Weapons/Guns/Gunshots/smg.ogg
  - type: Battery
    maxCharge: 100
    startingCharge: 100
  - type: BatteryAmmoProvider
    fireCost: 10
  - type: BatterySelfRecharger
    autoRechargeRate: 0

- type: damageModifierSet
  id: TestArcaneRegressionResistance
  coefficients:
    Ballistic: 0.5

- type: entity
  id: TestArcaneRegressionWall
  parent: [WallSolid]
  components:
  - type: Damageable
    damageModifierSet: TestArcaneRegressionResistance

- type: entity
  id: TestArcaneRegressionModularGun
  parent: [WeaponEnergyHoshi]
  components:
  - type: MeleeWeapon
    damage:
      types:
        Blunt: 8
    angle: 10
  - type: AmmoSelector
    prototypes: [HoshiDisable, HoshiBlade]
  - type: ArcaneModularGunModes
    modes:
      HoshiDisable:
        prefix: disable
        fireMode: SemiAuto
        blockShooting: false
        meleeDamage: null
        meleeAngle: null
      HoshiBlade:
        prefix: blade
        fireMode: SemiAuto
        blockShooting: true
        meleeDamage:
          types:
            Slash: 4
        meleeAngle: 50
""";
}

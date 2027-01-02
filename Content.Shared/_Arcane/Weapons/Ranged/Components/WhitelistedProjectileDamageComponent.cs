using Content.Shared.Damage;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;

namespace Content.Shared._Arcane.Weapons.Ranged.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class WhitelistedProjectileDamageComponent : Component
{
    /// <summary>
    /// Кто может получать урон от снаряда (например, только сущности с MobState).
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Урон, наносимый целям из Whitelist.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = new();

    /// <summary>
    /// Прошивать ли цели из Whitelist насквозь.
    /// </summary>
    [DataField]
    public bool PierceWhitelisted = true;

    /// <summary>
    /// Удалять ли снаряд при попадании в твёрдые препятствия не из Whitelist (стены, шлюзы).
    /// </summary>
    [DataField]
    public bool DeleteOnNonWhitelisted = true;

    [ViewVariables]
    public HashSet<EntityUid> HitEntities = new();
}

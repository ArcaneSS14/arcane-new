using Content.Arcane.Shared.PainFlash;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;

namespace Content.Arcane.Server.PainFlash;

public sealed class PainFlashSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PainFlashComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(Entity<PainFlashComponent> ent, ref DamageChangedEvent args)
    {
        if (!TryGetPain(args, out var damage))
            return;

        RaiseNetworkEvent(new PainFlashMessage(GetNetEntity(ent.Owner), damage), ent);
    }

    private static bool TryGetPain(DamageChangedEvent args, out FixedPoint2 damage)
    {
        damage = FixedPoint2.Zero;

        if (!args.DamageIncreased || args.DamageDelta is null)
            return false;

        foreach (var value in args.DamageDelta.DamageDict.Values)
        {
            if (value > 0)
                damage += value;
        }

        return damage > 0;
    }
}

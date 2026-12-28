using Content.Shared.Alert;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Weapons.Ranged;

public sealed partial class LinkedStaminaGunSystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private static readonly ProtoId<AlertPrototype> LinkedAlert = "LinkedElectrode";

    private void ShowLinkedAlert(EntityUid target)
    {
        if (!_mobState.IsDead(target))
            _alerts.ShowAlert(target, LinkedAlert);
    }

    [SubscribeLocalEvent]
    private void OnTargetMobStateChanged(Entity<EmbeddedContainerComponent> target, ref MobStateChangedEvent args)
    {
        if (_net.IsClient)
            return;

        if (args.NewMobState == MobState.Dead)
        {
            _alerts.ClearAlert(target.Owner, LinkedAlert);
            return;
        }

        // Reviving while still attached restores the indication, not the physical contact.
        if (args.OldMobState != MobState.Dead)
            return;

        foreach (var projectile in target.Comp.EmbeddedObjects)
        {
            if (TryComp<LinkedElectrodeComponent>(projectile, out var linked) && linked.Target == target.Owner)
            {
                ShowLinkedAlert(target);
                return;
            }
        }
    }
}

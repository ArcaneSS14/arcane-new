using Content.Server.Administration.Logs;
using Content.Server.Damage.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using ItemToggleComponent = Content.Shared.Item.ItemToggle.Components.ItemToggleComponent;
// Arcane-Start
using Content.Shared._Arcane.Administration;
using Content.Shared.Chemistry.Components;
using Content.Shared.Explosion.Components;
// Arcane-End

namespace Content.Server.Damage.Systems
{
    public sealed partial class DamageOnToolInteractSystem : EntitySystem
    {
        [Dependency] private Shared.Damage.Systems.DamageableSystem _damageableSystem = default!;
        [Dependency] private IAdminLogManager _adminLogger = default!;
        [Dependency] private SharedToolSystem _toolSystem = default!;
        [Dependency] private PunishmentRestrictionChecksSystem _punishment = default!; // Arcane

        public override void Initialize()
        {
            base.Initialize();

            SubscribeLocalEvent<DamageOnToolInteractComponent, InteractUsingEvent>(OnInteracted);
        }

        private void OnInteracted(EntityUid uid, DamageOnToolInteractComponent component, InteractUsingEvent args)
        {
            if (args.Handled)
                return;

            if (!TryComp<ItemToggleComponent>(args.Used, out var itemToggle))
                return;

            // Arcane-Start: An unlit welder must still reach its safe refilling interaction.
            if ((itemToggle.Activated || component.DefaultDamage != null && _toolSystem.HasQuality(args.Used, component.Tools)) &&
                (HasComp<ExplosiveComponent>(uid) || HasComp<ReagentTankComponent>(uid)) &&
                _punishment.BlockAction(args.User))
            {
                args.Handled = true;
                return;
            }
            // Arcane-End
            if (component.WeldingDamage is {} weldingDamage
            && TryComp(args.Used, out WelderComponent? welder)
            && itemToggle.Activated
            && !welder.TankSafe)
            {
                if (_damageableSystem.TryChangeDamage(args.Target, weldingDamage, out var dmg, origin: args.User))
                {
                    _adminLogger.Add(LogType.Damaged,
                        $"{ToPrettyString(args.User):user} used {ToPrettyString(args.Used):used} as a welder to deal {dmg.GetTotal():damage} damage to {ToPrettyString(args.Target):target}");
                }

                args.Handled = true;
            }
            else if (component.DefaultDamage is {} damage
                && _toolSystem.HasQuality(args.Used, component.Tools))
            {
                if (_damageableSystem.TryChangeDamage(args.Target, damage, out var dmg, origin: args.User))
                {
                    _adminLogger.Add(LogType.Damaged,
                        $"{ToPrettyString(args.User):user} used {ToPrettyString(args.Used):used} as a tool to deal {dmg.GetTotal():damage} damage to {ToPrettyString(args.Target):target}");
                }

                args.Handled = true;
            }
        }
    }
}

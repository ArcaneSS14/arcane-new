using Content.Shared._Arcane.Administration;
using Content.Shared.Mobs.Components;

namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class IngestionSystem
{
    [Dependency] private PunishmentRestrictionChecksSystem _punishment = default!;

    private bool BlockPunishmentFeeding(EntityUid user, EntityUid target, bool showPopup)
    {
        return user != target && HasComp<MobStateComponent>(target) && _punishment.BlockAction(user, showPopup);
    }
}

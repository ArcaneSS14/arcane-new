using System.Linq;
using Content.Client.AlertLevel;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Localizations;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.Cargo.UI;

public sealed partial class CargoConsoleMenu
{
    private Tooltip CreateProductRestrictionTooltip(CargoProductPrototype product)
    {
        var message = new FormattedMessage();
        var hasAvailabilityRule = product.RequiredAlerts != null || product.RequiredAccess != null;

        if (hasAvailabilityRule)
        {
            var alternatives = new List<string>(2);
            if (product.RequiredAlerts is { Count: > 0 } alerts)
                alternatives.Add(AlertLevelText.FormatColoredNames(_protoManager, alerts));

            if (product.RequiredAccess is { Count: > 0 } access)
            {
                var names = access.Select(id => _protoManager.Index(id).GetAccessLevelName())
                    .Distinct()
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                alternatives.Add(FormattedMessage.EscapeText(ContentLocalizationManager.FormatListToOr(names)));
            }

            if (alternatives.Count > 0)
            {
                message.AddText(Loc.GetString("cargo-console-product-restriction-available") + " ");
                message.AddMessage(FormattedMessage.FromMarkupOrThrow(ContentLocalizationManager.FormatListToOr(alternatives)));
            }
            else
            {
                message.AddText(Loc.GetString(product.RequiredAlerts != null && product.RequiredAccess == null
                    ? "cargo-console-product-restriction-no-alerts"
                    : "cargo-console-product-restriction-unavailable"));
            }
        }

        if (product.Cooldown > TimeSpan.Zero)
        {
            if (hasAvailabilityRule)
                message.PushNewline();

            var cooldown = product.Cooldown;
            var duration = cooldown.Ticks % TimeSpan.TicksPerMinute != 0
                ? Loc.GetString("cargo-console-product-restriction-duration-seconds", ("seconds", cooldown.TotalSeconds))
                : cooldown.TotalHours >= 1
                    ? ContentLocalizationManager.FormatPlaytime(cooldown)
                    : Loc.GetString("cargo-console-product-restriction-duration-minutes", ("minutes", cooldown.TotalMinutes));
            message.AddText(Loc.GetString("cargo-console-product-restriction-cooldown", ("duration", duration)));
        }

        var tooltip = new Tooltip { MaxWidth = 380, MouseFilter = MouseFilterMode.Ignore };
        tooltip.SetMessage(message);
        return tooltip;
    }
}

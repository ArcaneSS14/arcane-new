using System.Globalization;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared.Administration;
using Content.Shared.Administration.BanList;
using Content.Shared.Database;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.Administration.UI.BanPanel;

public sealed partial class BanPanel
{
    public event Action<int>? PardonPunishmentRequested;

    private bool _submittingBan;
    private bool IsPunishmentSelected => (Types) TypeOption.SelectedId is Types.DClass or Types.Pacifism or Types.HardPacifism;

    private uint? ReadDuration(DateTimeOffset now)
    {
        if (Multiplier == 0)
            return 0; // Explicit permanent selection.
        var text = TimeLine.Text.AsSpan().Trim();
        // Leave enough decimal precision for an exact multiplication by the largest unit (minutes per year).
        if (text.Length is 0 or > 22 ||
            !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture, out var amount) || amount < 0 || amount > uint.MaxValue)
            return null;
        var minutes = amount * Multiplier;
        if (minutes > uint.MaxValue || minutes != decimal.Truncate(minutes))
            return null;
        return Ban.IsDurationInRange((uint) minutes, now) ? (uint) minutes : null;
    }

    public void UpdateSubmissionPending(bool pending)
    {
        if (pending == _submittingBan)
            return;
        _submittingBan = pending;
        ResetSubmissionConfirmation();
        UpdateSubmitEnabled();
    }

    private void InitializePunishmentControls()
    {
        var presets = new (string Key, int Amount, Multipliers Unit)[]
        {
            ("ban-panel-preset-hour", 1, Multipliers.Hours),
            ("ban-panel-preset-day", 1, Multipliers.Days),
            ("ban-panel-preset-three-days", 3, Multipliers.Days),
            ("ban-panel-preset-week", 7, Multipliers.Days),
            ("ban-panel-preset-month", 30, Multipliers.Days),
            ("ban-panel-preset-permanent", 0, Multipliers.Permanent),
        };
        foreach (var (key, amount, unit) in presets)
        {
            var button = new Button { Text = Loc.GetString(key), HorizontalExpand = true };
            button.OnPressed += _ =>
            {
                ResetSubmissionConfirmation();
                TimeLine.Text = amount.ToString(CultureInfo.InvariantCulture);
                MultiplierOption.SelectId((int) unit);
                OnMultiplierChanged();
            };
            DurationPresets.AddChild(button);
        }
        UpdatePunishmentSelection();
        UpdateActivePunishments([], PunishmentListStatus.None);
    }

    private void ResetSubmissionConfirmation()
    {
        ButtonResetOn = null;
        SubmitButton.ModulateSelfOverride = null;
        SubmitButton.Text = SubmitActionCaption();
    }

    private string SubmitActionCaption() => Loc.GetString(_submittingBan ? "ban-panel-submitting"
        : IsPunishmentSelected ? "ban-panel-apply-restriction" : "ban-panel-submit");

    private string SelectedBanCaption() => Loc.GetString((Types) TypeOption.SelectedId switch
    {
        Types.Server => "ban-panel-server",
        Types.Role => "ban-panel-role",
        Types.DClass => "ban-panel-dclass",
        Types.Pacifism => "ban-panel-pacifism",
        Types.HardPacifism => "ban-panel-hard-pacifism",
        _ => "ban-panel-select",
    });

    private void UpdatePunishmentSelection()
    {
        ResetSubmissionConfirmation();
        EraseCheckbox.Visible = (Types) TypeOption.SelectedId == Types.Server;
        PunishmentHint.Visible = IsPunishmentSelected;
        if (IsPunishmentSelected)
            PunishmentHint.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString((Types) TypeOption.SelectedId switch
            {
                Types.DClass => "ban-panel-dclass-hint",
                Types.Pacifism => "ban-panel-pacifism-hint",
                _ => "ban-panel-hard-pacifism-hint",
            })));
    }

    public void UpdateActivePunishments(List<SharedBan> bans, PunishmentListStatus status = PunishmentListStatus.Ready)
    {
        for (var index = PunishmentRows.ChildCount - 1; index >= 0; index--)
            PunishmentRows.RemoveChild(PunishmentRows.GetChild(index));
        Tabs.SetTabTitle((int) TabNumbers.Punishments, bans.Count == 0
            ? Loc.GetString("ban-panel-punishments-tab")
            : Loc.GetString("ban-panel-punishments-tab-count", ("count", bans.Count)));
        ActivePunishmentSummary.Visible = bans.Count > 0 || status is PunishmentListStatus.Loading or PunishmentListStatus.Failed;
        if (status == PunishmentListStatus.None)
            return;
        if (status != PunishmentListStatus.Ready)
        {
            var message = FormattedMessage.FromUnformatted(Loc.GetString(status == PunishmentListStatus.Loading
                ? "ban-panel-restrictions-loading" : "ban-panel-restrictions-refresh-failed"));
            ActivePunishmentSummary.SetMessage(message);
            var row = new RichTextLabel { HorizontalExpand = true };
            row.SetMessage(message);
            PunishmentRows.AddChild(row);
            return;
        }
        var captions = new List<string>(bans.Count);
        foreach (var ban in bans)
        {
            var type = Loc.GetString(ban.Type switch
            {
                BanType.DClass => "ban-panel-dclass",
                BanType.Pacifism => "ban-panel-pacifism",
                BanType.HardPacifism => "ban-panel-hard-pacifism",
                _ => "ban-panel-unknown-type",
            });
            captions.Add($"{type} (#{ban.Id})");
            var description = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(4) };
            description.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("ban-panel-active-punishment",
                ("type", type), ("id", ban.Id ?? 0), ("reason", ban.Reason),
                ("issued", ban.BanTime.ToLocalTime().ToString("g")),
                ("expires", ban.ExpirationTime?.ToLocalTime().ToString("g") ?? Loc.GetString("punishment-ban-expires-permanent")),
                ("admin", ban.BanningAdminName ?? Loc.GetString("system-user")))));
            PunishmentRows.AddChild(description);
            var pardon = new ConfirmButton
            {
                Text = Loc.GetString("ban-panel-pardon"),
                ConfirmationText = Loc.GetString("ban-panel-pardon-confirm", ("id", ban.Id ?? 0)),
                ResetTime = TimeSpan.FromSeconds(3),
                Disabled = !HasBanFlag || ban.Id == null,
            };
            pardon.OnPressed += _ =>
            {
                if (ban.Id is { } id)
                {
                    pardon.Disabled = true;
                    PardonPunishmentRequested?.Invoke(id);
                }
            };
            PunishmentRows.AddChild(pardon);
            var separator = new Separator { Margin = new Thickness(4) };
            separator.StyleClasses.Add(StyleClass.LowDivider);
            PunishmentRows.AddChild(separator);
        }
        ActivePunishmentSummary.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("ban-panel-active-summary",
            ("restrictions", string.Join(", ", captions)))));
        if (bans.Count == 0)
            PunishmentRows.AddChild(new Label { Text = Loc.GetString("ban-panel-no-active-punishments") });
    }
}

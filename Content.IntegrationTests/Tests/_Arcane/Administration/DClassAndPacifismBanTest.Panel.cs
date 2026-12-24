#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Utility;
using ClientBanPanel = Content.Client.Administration.UI.BanPanel.BanPanel;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task BanPanelPresetsSubmitTheChosenDurationAndScopeErasureToServerBans()
    {
        ClientBanPanel panel = null!;
        Ban? submitted = null;
        await OverrideCVar(Side.Server, CCVars.ServerBanErasePlayer, true);
        try
        {
            await Client.WaitPost(() =>
            {
                panel = new ClientBanPanel();
                panel.OpenCentered();
                panel.UpdateBanFlag(true);
                panel.UpdatePlayerData("PresetTestPlayer");
                panel.FindControl<TextEdit>("ReasonTextEdit").TextRope = new Rope.Leaf("Preset duration regression");
                panel.BanSubmitted += ban => submitted = ban;
                Assert.That(panel.FindControl<CheckBox>("EraseCheckbox").Visible, Is.False);
                Assert.That(panel.FindControl<CheckBox>("EraseCheckbox").Pressed, Is.True,
                    "Opening with no type selected must preserve the server-erasure default.");
            });
            await SelectPanelOption(panel, "TypeOption", "ban-panel-server");
            await Client.WaitAssertion(() =>
            {
                Assert.That(panel.FindControl<CheckBox>("EraseCheckbox").Visible, Is.True);
                Assert.That(panel.FindControl<CheckBox>("EraseCheckbox").Pressed, Is.True);
            });
            var durations = new uint[] { 60, 1440, 4320, 10080, 43200, 0 };
            for (var index = 0; index < durations.Length; index++)
            {
                Button preset = null!;
                Button submit = null!;
                await Client.WaitPost(() =>
                {
                    submitted = null;
                    preset = (Button) panel.FindControl<BoxContainer>("DurationPresets").GetChild(index);
                    submit = panel.FindControl<Button>("SubmitButton");
                });
                await ClickPanelControl(preset);
                await ClickPanelControl(submit);
                await ClickPanelControl(submit);
                var expected = durations[index];
                await Client.WaitAssertion(() =>
                {
                    Assert.That(submitted, Is.Not.Null);
                    Assert.That(submitted!.BanDurationMinutes, Is.EqualTo(expected));
                    Assert.That(submitted.Erase, Is.True);
                });
            }
            await SelectPanelOption(panel, "TypeOption", "ban-panel-pacifism");
            await Client.WaitAssertion(() => Assert.That(panel.FindControl<CheckBox>("EraseCheckbox").Visible, Is.False));
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            await Client.WaitAssertion(() => Assert.That(submitted!.Erase, Is.False));
            submitted = null;
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            Assert.That(submitted, Is.Null, "A third click must not repeat the confirmed action.");

            await SelectPanelOption(panel, "MultiplierOption", "ban-panel-minutes");
            await Client.WaitAssertion(() =>
            {
                var time = panel.FindControl<LineEdit>("TimeLine");
                foreach (var invalid in new[] { "", "-1", "NaN", "1e309", uint.MaxValue.ToString(), 0.5m.ToString() })
                {
                    time.SetText(invalid, invokeEvent: true);
                    Assert.That(panel.FindControl<Button>("SubmitButton").Disabled, Is.True, invalid);
                }
            });
            await SelectPanelOption(panel, "MultiplierOption", "ban-panel-hours");
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            await Client.WaitAssertion(() => Assert.That(submitted?.BanDurationMinutes, Is.EqualTo(30)));
            await Client.WaitAssertion(() =>
            {
                var button = panel.FindControl<Button>("SubmitButton");
                panel.UpdateSubmissionPending(true);
                Assert.That(button.Disabled, Is.True);
                panel.UpdateSubmissionPending(false);
                Assert.That(button.Disabled, Is.False);
                var noRestrictions = Client.Resolve<ILocalizationManager>().GetString("ban-panel-no-active-punishments");
                panel.UpdateActivePunishments([], PunishmentListStatus.Loading);
                Assert.That(panel.FindControl<RichTextLabel>("ActivePunishmentSummary").Visible, Is.True);
                var rows = panel.FindControl<BoxContainer>("PunishmentRows");
                Assert.That(rows.Children.OfType<Label>().Any(label => label.Text == noRestrictions), Is.False);
                panel.UpdateActivePunishments([], PunishmentListStatus.Ready);
                Assert.That(rows.Children.OfType<Label>().Single().Text, Is.EqualTo(noRestrictions));
                panel.UpdateActivePunishments([new Content.Shared.Administration.BanList.SharedBan(123,
                    Content.Shared.Database.BanType.Pacifism, [], [], [], DateTime.UtcNow, null, "Selected player A", null, null, null)]);
                Assert.That(panel.FindControl<BoxContainer>("PunishmentRows").Children.OfType<Content.Client.UserInterface.Controls.ConfirmButton>(), Is.Not.Empty);
                panel.PlayerChanged += _ => Assert.That(panel.FindControl<BoxContainer>("PunishmentRows").Children.OfType<Content.Client.UserInterface.Controls.ConfirmButton>(), Is.Empty);
                panel.OnPlayerSelectionChanged(null);
                Assert.That(panel.FindControl<BoxContainer>("PunishmentRows").Children.OfType<Content.Client.UserInterface.Controls.ConfirmButton>(), Is.Empty);
                panel.FindControl<CheckBox>("IpCheckbox").Pressed = false;
                panel.FindControl<CheckBox>("HwidCheckbox").Pressed = false;
                panel.FindControl<CheckBox>("LastConnCheckbox").Pressed = false;
                panel.FindControl<LineEdit>("IpLine").Text = "192.0.2.27";
            });
            var submitButton = panel.FindControl<Button>("SubmitButton");
            await ClickPanelControl(panel.FindControl<CheckBox>("PlayerCheckbox"));
            await Client.WaitAssertion(() => Assert.That(submitButton.Disabled, Is.True, "An empty selection cannot be submitted."));
            await ClickPanelControl(panel.FindControl<CheckBox>("IpCheckbox"));
            await Client.WaitAssertion(() =>
            {
                panel.UpdateSubmissionPending(true);
                panel.UpdatePlayerData(string.Empty);
                panel.UpdateSubmissionPending(false);
                Assert.That(submitButton.Disabled, Is.False, "An IP-only submission can be retried without an account.");
                submitted = null;
            });
            await ClickPanelControl(submitButton);
            await ClickPanelControl(submitButton);
            await Client.WaitAssertion(() =>
            {
                Assert.That(submitted, Is.Not.Null);
                Assert.That(submitted!.Target, Is.Null);
                Assert.That(submitted.IpAddress, Is.EqualTo("192.0.2.27"));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                panel?.Close();
            });
        }
    }

    private async Task SelectPanelOption(ClientBanPanel panel, string controlName, string key)
    {
        OptionButton types = null!;
        Button option = null!;
        await Client.WaitPost(() =>
        {
            types = panel.FindControl<OptionButton>(controlName);
            var caption = Client.Resolve<ILocalizationManager>().GetString(key);
            option = types.OptionsScroll.GetChild(0).GetChild(1).Children.OfType<Button>().Single(button => button.Text == caption);
        });
        await ClickPanelControl(types);
        await ClickPanelControl(option);
    }

    private async Task ClickPanelControl(BaseButton button)
    {
        await Client.WaitPost(() => button.Mode = BaseButton.ActionMode.Press);
        await Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down,
            default, default, default, default));
        await Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up,
            default, default, default, default));
    }
}

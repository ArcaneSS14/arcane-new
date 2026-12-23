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
            await SelectPanelType(panel, "ban-panel-server");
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
            await SelectPanelType(panel, "ban-panel-pacifism");
            await Client.WaitAssertion(() => Assert.That(panel.FindControl<CheckBox>("EraseCheckbox").Visible, Is.False));
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            await ClickPanelControl(panel.FindControl<Button>("SubmitButton"));
            await Client.WaitAssertion(() => Assert.That(submitted!.Erase, Is.False));
            await Client.WaitAssertion(() =>
            {
                panel.UpdateActivePunishments([new Content.Shared.Administration.BanList.SharedBan(123,
                    Content.Shared.Database.BanType.Pacifism, [], [], [], DateTime.UtcNow, null, "Selected player A", null, null, null)]);
                Assert.That(panel.FindControl<BoxContainer>("PunishmentRows").Children.OfType<Content.Client.UserInterface.Controls.ConfirmButton>(), Is.Not.Empty);
                panel.PlayerChanged += _ => Assert.That(panel.FindControl<BoxContainer>("PunishmentRows").Children.OfType<Content.Client.UserInterface.Controls.ConfirmButton>(), Is.Empty);
                panel.OnPlayerSelectionChanged(null);
                Assert.That(panel.FindControl<BoxContainer>("PunishmentRows").Children.OfType<Content.Client.UserInterface.Controls.ConfirmButton>(), Is.Empty);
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

    private async Task SelectPanelType(ClientBanPanel panel, string key)
    {
        OptionButton types = null!;
        Button option = null!;
        await Client.WaitPost(() =>
        {
            types = panel.FindControl<OptionButton>("TypeOption");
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

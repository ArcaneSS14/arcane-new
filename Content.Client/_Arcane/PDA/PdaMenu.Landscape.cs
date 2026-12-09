using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Content.Client._Arcane.PDA;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.PDA;

public sealed partial class PdaMenu
{
    // Match the physical rails, screen borders and inset around the MedTek view.
    private float MedicalScreenWidth => Math.Max(Size.X - 114f, 360f);

    private void ConfigureLandscapeLayout()
    {
        foreach (var button in new[]
                 {
                     FlashLightToggleButton, EjectPenButton, EjectPaperButton, EjectIdButton,
                     EjectPaiButton, PowerOffButton
                 })
        {
            button.Orphan();
            button.SetSize = new Vector2(32f, 30f);
            button.HorizontalAlignment = HAlignment.Center;
            button.BorderThickness = new Thickness(1);
            HardwareRail.AddChild(button);
        }

        // The middle tab is allowed to give space back to the navigation and close buttons.
        ProgramTitle.FindControl<Label>("Label").ClipText = true;
    }

    private void ResizeLandscapeLayout()
    {
        var width = Size.X - 106f;
        var programColumns = width >= 720f ? 3 : width >= 440f ? 2 : 1;
        if (ProgramList.Columns != programColumns)
            ProgramList.Columns = programColumns;

        var settingsColumns = width >= 580f ? 2 : 1;
        if (Settings.Columns != settingsColumns)
            Settings.Columns = settingsColumns;

        var dashboardOrientation = width >= 500f
            ? BoxContainer.LayoutOrientation.Horizontal
            : BoxContainer.LayoutOrientation.Vertical;
        if (DashboardCards.Orientation != dashboardOrientation)
            DashboardCards.Orientation = dashboardOrientation;
    }

    private void ApplyLandscapeChrome(in PdaInteriorPalette palette, Color? explicitText)
    {
        foreach (var child in NavigationBar.Children)
        {
            if (child is PdaNavigationButton nav)
                PdaInteriorTheme.ApplyNavButton(nav, palette);
        }

        foreach (var child in HardwareRail.Children)
        {
            if (child is not PdaNavigationButton nav)
                continue;

            var activeFg = nav == FlashLightToggleButton && explicitText == null ? "#EAEFBB" : null;
            PdaInteriorTheme.ApplyNavButton(nav, palette, activeFg);
        }

        var panel = new StyleBoxFlat
        {
            BackgroundColor = palette.PanelBg,
            BorderColor = palette.Divider,
            BorderThickness = new Thickness(1),
        };
        IdentityCard.PanelOverride = panel;
        StationCard.PanelOverride = panel;
    }
}

using System.Numerics;
using Content.Client._Arcane.PDA;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.PDA;

public sealed partial class PdaMenu
{
    private float ScreenWidth => Math.Max(Size.X - (IsLandscape ? 106f : 32f), 0);
    private float MedicalScreenWidth => Math.Max(ScreenWidth - 8f, 0);

    /// <summary>
    /// Requests rotation of the physical PDA using its bound interface.
    /// </summary>
    public event Action? OnRotateRequested;

    /// <summary>
    /// Applies the orientation reported by the PDA's authoritative state.
    /// </summary>
    public void SetPdaOrientation(bool landscape)
    {
        if (landscape == IsLandscape)
            return;

        ApplyHandsetOrientation(landscape);
        ResizeLandscapeLayout();
    }

    private void ConfigureLandscapeLayout()
    {
        RotateButton.IconTexture = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/rotate_cw.svg.192dpi.png"));
        RotateButton.BorderThickness = new Thickness(1);
        RotateButton.OnPressed += _ => OnRotateRequested?.Invoke();

        foreach (var button in new[]
                 {
                     FlashLightToggleButton, EjectPenButton, EjectPaperButton, EjectIdButton,
                     EjectPaiButton, PowerOffButton
                 })
        {
            button.Orphan();
            button.SetSize = new Vector2(32f, 28f);
            button.HorizontalAlignment = HAlignment.Center;
            button.VerticalAlignment = VAlignment.Center;
            button.BorderThickness = new Thickness(1);
            HardwareRail.AddChild(button);
        }

        var title = ProgramTitle.FindControl<Label>("Label");
        title.ClipText = true;
        title.HorizontalAlignment = HAlignment.Stretch;
        title.Align = Label.AlignMode.Center;
        ProgramView.OnChildAdded += ApplyAppLayout;
        ApplyHandsetOrientation(false);
        ResizeLandscapeLayout();
    }

    private void ApplyAppLayout(Control control)
    {
        if (control is IPdaLayoutAware app)
            app.ApplyPdaLayout(IsLandscape, ScreenWidth);
    }

    private void ResizeLandscapeLayout()
    {
        var width = ScreenWidth;
        ProductLabel.Visible = width >= 455f;
        var programColumns = IsLandscape && width >= 725f ? 3 : width >= 430f ? 2 : 1;
        if (ProgramList.Columns != programColumns)
            ProgramList.Columns = programColumns;

        var settingsColumns = IsLandscape && width >= 580f ? 2 : 1;
        if (Settings.Columns != settingsColumns)
            Settings.Columns = settingsColumns;

        var dashboardOrientation = IsLandscape && width >= 500f
            ? BoxContainer.LayoutOrientation.Horizontal
            : BoxContainer.LayoutOrientation.Vertical;
        if (DashboardCards.Orientation != dashboardOrientation)
            DashboardCards.Orientation = dashboardOrientation;

        foreach (var child in ProgramView.Children)
            ApplyAppLayout(child);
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

        PdaInteriorTheme.ApplyNavButton(RotateButton, palette);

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

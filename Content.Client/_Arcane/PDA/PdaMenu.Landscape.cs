using System.Linq;
using Content.Client._Arcane.PDA;
using Content.Client.CartridgeLoader.Cartridges;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.PDA;

public sealed partial class PdaMenu
{
    private float ScreenWidth => DisplayContentWidth;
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
        RotateButton.OnPressed += _ => OnRotateRequested?.Invoke();
        WindowCloseButton.OnPressed += _ => Close();

        var title = ProgramTitle.FindControl<Label>("Label");
        title.ClipText = true;
        title.HorizontalAlignment = HAlignment.Stretch;
        title.Align = Label.AlignMode.Center;
        ProgramView.OnChildAdded += ApplyAppLayout;
        OnViewChanged += UpdateManifestCloseDivider;
        ApplyHandsetOrientation(false);
        ResizeLandscapeLayout();
    }

    private void UpdateManifestCloseDivider(int view)
    {
        // The narrow layout already keeps the device actions and window close on separate rows.
        ManifestCloseDivider.Visible = DeviceControls.Parent == NavigationBar
            && view == ProgramContentView
            && ProgramView.Children.Any(child => child is CrewManifestUiFragment);
    }

    private void ApplyAppLayout(Control control)
    {
        if (control is IPdaLayoutAware app)
            app.ApplyPdaLayout(IsLandscape, ScreenWidth);
    }

    private void FitDeviceControls(float width)
    {
        // Keep the tabs readable in tiny windows: actions stay at the top, just below the main row.
        var compact = width < 470f;
        var target = compact ? CompactDeviceControlsHost : NavigationBar;
        if (DeviceControls.Parent == target)
            return;

        DeviceControls.Orphan();
        target.AddChild(DeviceControls);
        if (!compact)
            DeviceControls.SetPositionInParent(ManifestCloseDivider.GetPositionInParent());

        CompactDeviceControlsHost.Visible = compact;
        UpdateManifestCloseDivider(_currentView);
    }

    private void ResizeLandscapeLayout()
    {
        var width = ScreenWidth;
        FitDeviceControls(width);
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

        foreach (var child in DeviceControls.Children)
        {
            if (child is not PdaNavigationButton nav)
                continue;

            var activeFg = nav == FlashLightToggleButton && explicitText == null ? "#EAEFBB" : null;
            PdaInteriorTheme.ApplyNavButton(nav, palette, activeFg);
        }

        ManifestCloseDivider.PanelOverride = new StyleBoxFlat { BackgroundColor = palette.FgMuted };
        WindowCloseButton.ModulateSelfOverride = palette.FgMuted;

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

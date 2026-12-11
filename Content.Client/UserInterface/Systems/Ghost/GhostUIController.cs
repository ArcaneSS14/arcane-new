using Content.Client.Gameplay;
using Content.Client.Ghost;
using Content.Client.UserInterface.Systems.Gameplay;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Shared.Ghost.Components;
using Content.Shared.Ghost.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;

// Arcane-Start
using Content.Arcane.Common.Thunderdome;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
// Arcane-End

namespace Content.Client.UserInterface.Systems.Ghost;

// TODO hud refactor BEFORE MERGE fix ghost gui being too far up
public sealed partial class GhostUIController : UIController, IOnSystemChanged<GhostSystem>
{
    [Dependency] private IEntityNetworkManager _net = default!;
    [Dependency] private IConfigurationManager _configuration = default!; // Arcane
    [UISystemDependency] private readonly GhostSystem? _system = default;
    // Arcane-Start: pace rapid close/reopen without leaving an empty window.
    [Dependency] private IGameTiming _warpTiming = default!;
    private static readonly TimeSpan WarpRequestSpacing = TimeSpan.FromMilliseconds(850);
    private TimeSpan _nextWarpRequest;
    private int _warpRequestGeneration;
    private bool _awaitingWarpResponse;
    // Arcane-End

    private GhostGui? Gui => UIManager.GetActiveUIWidgetOrNull<GhostGui>();

    public static event Action<GhostGui>? OnGuiLoaded; // Trauma

    public override void Initialize()
    {
        base.Initialize();

        var gameplayStateLoad = UIManager.GetUIController<GameplayStateLoadController>();
        gameplayStateLoad.OnScreenLoad += OnScreenLoad;
        gameplayStateLoad.OnScreenUnload += OnScreenUnload;
    }

    private void OnScreenLoad()
    {
        LoadGui();
    }

    private void OnScreenUnload()
    {
        UnloadGui();
    }

    public void OnSystemLoaded(GhostSystem system)
    {
        system.PlayerRemoved += OnPlayerRemoved;
        system.PlayerUpdated += OnPlayerUpdated;
        system.PlayerAttached += OnPlayerAttached;
        system.PlayerDetached += OnPlayerDetached;
        system.GhostWarpsResponse += OnWarpsResponse;
        system.GhostRoleCountUpdated += OnRoleCountUpdated;
        system.ThunderdomePopulationUpdated += UpdateThunderdomePopulation; // Arcane
    }

    public void OnSystemUnloaded(GhostSystem system)
    {
        system.PlayerRemoved -= OnPlayerRemoved;
        system.PlayerUpdated -= OnPlayerUpdated;
        system.PlayerAttached -= OnPlayerAttached;
        system.PlayerDetached -= OnPlayerDetached;
        system.GhostWarpsResponse -= OnWarpsResponse;
        system.GhostRoleCountUpdated -= OnRoleCountUpdated;
        system.ThunderdomePopulationUpdated -= UpdateThunderdomePopulation; // Arcane
    }

    public void UpdateGui()
    {
        if (Gui == null)
        {
            return;
        }

        Gui.Visible = _system?.IsGhost ?? false;
        // Arcane-Start
        Gui.ThunderdomeButton.Visible = _configuration.GetCVar(ThunderdomeCVars.Enabled);
        UpdateThunderdomePopulation(_system?.ThunderdomePopulation ?? 0);
        // Arcane-End
        Gui.Update(_system?.AvailableGhostRoleCount, _system?.Player?.CanReturnToBody, _system?.Player?.CanTakeGhostRoles); // Goob edit
    }

    private void OnPlayerRemoved(GhostComponent component)
    {
        Gui?.Hide();
    }

    private void OnPlayerUpdated(GhostComponent component)
    {
        UpdateGui();
    }

    private void OnPlayerAttached(GhostComponent component)
    {
        if (Gui == null)
            return;

        Gui.Visible = true;
        UpdateGui();
    }

    private void OnPlayerDetached()
    {
        Gui?.Hide();
    }

    private void OnWarpsResponse(GhostWarpsResponseEvent msg)
    {
        if (Gui?.TargetWindow is not { IsOpen: true } window) // Arcane-Edit: { } > { IsOpen: true }
            return;

        // Arcane-Start: Late responses cannot acknowledge a new menu opening.
        if (msg.RequestId != _warpRequestGeneration)
            return;

        _awaitingWarpResponse = false;
        // Arcane-End
        window.UpdateWarps(msg.Warps);
        window.Populate();
    }

    private void OnRoleCountUpdated(GhostUpdateGhostRoleCountEvent msg)
    {
        UpdateGui();
    }

    private void OnWarpClicked(NetEntity player)
    {
        var msg = new GhostWarpToTargetRequestEvent(player);
        _net.SendSystemNetworkMessage(msg);
    }

    private void OnGhostnadoClicked()
    {
        var msg = new GhostnadoRequestEvent();
        _net.SendSystemNetworkMessage(msg);
    }

    private void OnWarpToRandomFollowedClicked()
    {
        var msg = new WarpToRandomFollowedRequestEvent();
        _net.SendSystemNetworkMessage(msg);
    }

    private void OnWarpToRandomClicked()
    {
        var msg = new WarpToRandomRequestEvent();
        _net.SendSystemNetworkMessage(msg);
    }

    public void LoadGui()
    {
        if (Gui == null)
            return;

        OnGuiLoaded?.Invoke(Gui); // Trauma
        Gui.RequestWarpsPressed += RequestWarps;
        Gui.ReturnToBodyPressed += ReturnToBody;
        Gui.GhostRolesPressed += GhostRolesPressed;
        Gui.ThunderdomeButton.OnPressed += OnThunderdomePressed; // Arcane
        Gui.TargetWindow.WarpClicked += OnWarpClicked;
        Gui.TargetWindow.OnGhostnadoClicked += OnGhostnadoClicked;
        Gui.TargetWindow.OnWarpToRandomFollowedClicked += OnWarpToRandomFollowedClicked;
        Gui.TargetWindow.OnWarpToRandomClicked += OnWarpToRandomClicked;

        UpdateGui();
    }

    public void UnloadGui()
    {
        if (Gui == null)
            return;

        Gui.RequestWarpsPressed -= RequestWarps;
        Gui.ReturnToBodyPressed -= ReturnToBody;
        Gui.GhostRolesPressed -= GhostRolesPressed;
        Gui.ThunderdomeButton.OnPressed -= OnThunderdomePressed; // Arcane
        Gui.TargetWindow.WarpClicked -= OnWarpClicked;

        Gui.Hide();
    }

    private void ReturnToBody()
    {
        _system?.ReturnToBody();
    }

    private void RequestWarps()
    {
        // Arcane-Edit-Start: one snapshot per menu opening.
        if (Gui?.TargetWindow is not { } window)
            return;

        var alreadyOpen = window.IsOpen;
        var viewport = UIManager.WindowRoot.Size;
        if (viewport.X > 0 && viewport.Y > 0)
        {
            window.MinSize = System.Numerics.Vector2.Min(window.MinSize, viewport);
            window.SetSize = System.Numerics.Vector2.Min(window.SetSize, viewport);
        }

        window.OpenCentered();
        if (!alreadyOpen)
        {
            window.Populate();
            var generation = ++_warpRequestGeneration;
            var delay = _nextWarpRequest - _warpTiming.RealTime;
            if (delay > TimeSpan.Zero)
                Timer.Spawn(delay, () => RequestIfOpen(isRetry: false));
            else
                RequestIfOpen(isRetry: false);

            void RequestIfOpen(bool isRetry)
            {
                if (generation != _warpRequestGeneration || !window.IsOpen || Gui?.TargetWindow != window ||
                    (isRetry && !_awaitingWarpResponse) || _system is not { IsGhost: true } system)
                    return;

                _nextWarpRequest = _warpTiming.RealTime + WarpRequestSpacing;
                _awaitingWarpResponse = true;
                system.RequestWarps(generation);

                // An early request can be dropped by the server's cooldown. Keep one retry pending until a reply.
                Timer.Spawn(WarpRequestSpacing, () => RequestIfOpen(isRetry: true));
            }
        }
        // Arcane-Edit-End
    }

    private void GhostRolesPressed()
    {
        _system?.OpenGhostRoles();
    }

    // Arcane-Start
    private void UpdateThunderdomePopulation(int count)
    {
        if (Gui is { } gui)
            gui.ThunderdomeButton.Text = Loc.GetString("thunderdome-ghost-button-count", ("count", count));
    }

    private void OnThunderdomePressed(Robust.Client.UserInterface.Controls.BaseButton.ButtonEventArgs args) =>
        _net.SendSystemNetworkMessage(new ThunderdomeJoinEvent());
    // Arcane-End
}

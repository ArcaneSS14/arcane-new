using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.PainFlash;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Arcane.Client.PainFlash;

public sealed partial class PainFlashSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;

    private PainFlashOverlay _overlay = default!;
    private bool _painFlashEnabled = true;
    private float _painFlashIntensity = 1f;

    private bool IsPainFlashVisible => _painFlashEnabled && _painFlashIntensity > 0f;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new PainFlashOverlay();

        SubscribeLocalEvent<PainFlashComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<PainFlashComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PainFlashComponent, LocalPlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PainFlashComponent, LocalPlayerDetachedEvent>(OnPlayerDetached);
        SubscribeNetworkEvent<PainFlashMessage>(OnPainFlashMessage);

        _config.OnValueChanged(ArcaneCVars.PainFlashEnabled, OnPainFlashEnabledChanged, invokeImmediately: true);
        _config.OnValueChanged(ArcaneCVars.PainFlashIntensity, OnPainFlashIntensityChanged, invokeImmediately: true);
    }

    public override void Shutdown()
    {
        _config.UnsubValueChanged(ArcaneCVars.PainFlashEnabled, OnPainFlashEnabledChanged);
        _config.UnsubValueChanged(ArcaneCVars.PainFlashIntensity, OnPainFlashIntensityChanged);
        _overlayManager.RemoveOverlay(_overlay);
        _overlay.Reset();

        base.Shutdown();
    }

    private void OnPainFlashEnabledChanged(bool enabled)
    {
        _painFlashEnabled = enabled;
        UpdateOverlayIntensity();
    }

    private void OnPainFlashIntensityChanged(float intensity)
    {
        _painFlashIntensity = float.IsFinite(intensity)
            ? Math.Clamp(intensity, 0f, 1f)
            : 1f;
        UpdateOverlayIntensity();
    }

    private void UpdateOverlayIntensity()
    {
        _overlay.Intensity = IsPainFlashVisible ? _painFlashIntensity : 0f;

        if (!IsPainFlashVisible)
            _overlay.Reset();
    }

    private void OnPlayerAttached(Entity<PainFlashComponent> ent, ref LocalPlayerAttachedEvent args)
    {
        EnableOverlay();
    }

    private void OnPlayerDetached(Entity<PainFlashComponent> ent, ref LocalPlayerDetachedEvent args)
    {
        DisableOverlay();
    }

    private void OnInit(Entity<PainFlashComponent> ent, ref ComponentInit args)
    {
        if (_player.LocalEntity == ent.Owner)
            EnableOverlay();
    }

    private void OnShutdown(Entity<PainFlashComponent> ent, ref ComponentShutdown args)
    {
        if (_player.LocalEntity == ent.Owner)
            DisableOverlay();
    }

    private void EnableOverlay()
    {
        _overlayManager.AddOverlay(_overlay);
        _overlay.Reset();
    }

    private void DisableOverlay()
    {
        _overlayManager.RemoveOverlay(_overlay);
        _overlay.Reset();
    }

    private void OnPainFlashMessage(PainFlashMessage message)
    {
        if (!IsPainFlashVisible)
            return;

        if (GetNetEntity(_player.LocalEntity) != message.Entity)
            return;

        // A damage event does not carry a prediction ID shared by client and server.
        // Play only confirmed damage rather than pairing unrelated hits by tick or damage.
        _overlay.AddPain(message.Damage);
    }
}

using Content.Shared.Popups;
using Content.Trauma.Shared.Paint;
using Robust.Shared.Network;

namespace Content.Arcane.Shared.Vehicles;

/// <summary>
/// Routes spray-can paint to the same bodywork layer as the powered spray painter.
/// </summary>
public sealed partial class PitbikeSprayCanSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _paintPopup = default!;

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PitbikeComponent, PaintAttemptEvent>(OnPaintAttempt);
        SubscribeLocalEvent<PitbikeComponent, PaintApplicationOverrideEvent>(OnApplyPaint);
    }

    private void OnPaintAttempt(Entity<PitbikeComponent> bike, ref PaintAttemptEvent args)
    {
        if (args.Cancelled || !_appearance.TryGetData<Color>(bike.Owner, PitbikePaintVisuals.Color, out var color)
            || color != args.Color)
            return;

        _paintPopup.PopupEntity(Loc.GetString("pitbike-paint-same-color"), bike.Owner, args.User);
        args.Cancelled = true;
    }

    /// <summary>
    /// Persists the bodywork paint tint on the bike and updates its replicated appearance data.
    /// </summary>
    public void SetPaintColor(Entity<PitbikeComponent> bike, Color color)
    {
        bike.Comp.PaintColor = color;
        _appearance.SetData(bike.Owner, PitbikePaintVisuals.Color, color);
    }

    private void OnApplyPaint(Entity<PitbikeComponent> bike, ref PaintApplicationOverrideEvent args)
    {
        if (args.Handled)
            return;

        // Prevent the generic full-sprite tint on both sides; the paint layer is server-owned.
        args.Handled = true;
        if (_net.IsServer)
            SetPaintColor(bike, args.Color);
    }
}

using Content.Shared.Mech;
using Content.Shared._Arcane.Mech; // Arcane
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Robust.Client.GameObjects;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.Mech;

/// <inheritdoc/>
public sealed partial class MechSystem : SharedMechSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MechComponent, AppearanceChangeEvent>(OnAppearanceChanged);
    }

    private void OnAppearanceChanged(EntityUid uid, MechComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (!_sprite.LayerExists((uid, args.Sprite), MechVisualLayers.Base))
            return;

        var state = component.BaseState;
        var drawDepth = DrawDepth.Mobs;
        if (component.BrokenState != null && _appearance.TryGetData<bool>(uid, MechVisuals.Broken, out var broken, args.Component) && broken)
        {
            state = component.BrokenState;
            drawDepth = DrawDepth.SmallMobs;
        }
        // Arcane-Start: Savannah has a sprite for each real seat occupancy.
        else if (TryComp<MechCrewComponent>(uid, out var crewVisual) && crewVisual.StatePrefix is { } prefix &&
            _appearance.TryGetData<MechCrewOccupancy>(uid, MechVisuals.CrewOccupancy, out var crew, args.Component))
        {
            state = crew switch
            {
                MechCrewOccupancy.Driver => prefix + "_0_1",
                MechCrewOccupancy.Gunner => prefix + "_1_0",
                (MechCrewOccupancy.Driver | MechCrewOccupancy.Gunner) => prefix + "_1_1",
                _ => prefix + "_0_0",
            };
            if ((crew & MechCrewOccupancy.Driver) != 0 &&
                _appearance.TryGetData<bool>(uid, MechVisuals.SkyfallPose, out var posed, args.Component) && posed)
            {
                state = (crew & MechCrewOccupancy.Gunner) != 0 ? prefix + "_leap_1_1" : prefix + "_leap_0_1";
            }
            else if (crew == MechCrewOccupancy.Empty)
                drawDepth = DrawDepth.SmallMobs;
        }
        // Arcane-End
        else if (component.OpenState != null && _appearance.TryGetData<bool>(uid, MechVisuals.Open, out var open, args.Component) && open)
        {
            state = component.OpenState;
            drawDepth = DrawDepth.SmallMobs;
        }

        _sprite.LayerSetRsiState((uid, args.Sprite), MechVisualLayers.Base, state);
        _sprite.SetDrawDepth((uid, args.Sprite), (int)drawDepth);
    }
}

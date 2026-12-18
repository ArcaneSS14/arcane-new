// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Camera;

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Contributes the scope to the standard eye pipeline, which also handles blindness and camera recoil.
/// </summary>
public sealed partial class RifleScopeViewSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    [SubscribeLocalEvent]
    private void OnGetOffset(Entity<ActiveRifleScopeComponent> ent, ref GetEyeOffsetEvent args)
    {
        var facing = _transform.GetWorldRotation(Transform(ent)).RotateVec(Vector2.UnitY);
        args.Offset -= facing * ent.Comp.Offset;
    }

    [SubscribeLocalEvent]
    private void OnGetPvs(Entity<ActiveRifleScopeComponent> ent, ref GetEyePvsScaleEvent args)
    {
        args.Scale += ent.Comp.PvsIncrease;
    }
}

// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Trauma.Common.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;
using Content.Shared.Projectiles; // Arcane

namespace Content.Goobstation.Shared.GrabReleaseBind;

/// <summary>
/// This handle binding the resist grab key
/// </summary>
public sealed partial class GrabReleaseBindSystem : EntitySystem
{
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedProjectileSystem _projectile = default!; // Arcane

    /// <inheritdoc/>
    public override void Initialize()
    {
        CommandBinds.Builder
            .Bind(TraumaKeyFunctions.ResistGrab,
                InputCmdHandler.FromDelegate(HandleResistGrab, handle: false, outsidePrediction: false))
            .Register<GrabReleaseBindSystem>();
    }

    private void HandleResistGrab(ICommonSession? session)
    {
        if (session?.AttachedEntity is not { } uid || _projectile.TryResistEmbedded(uid)) // Arcane-Edit: Pullable lookup > Try embedded resistance first
            return;

        // Arcane-Edit-Start
        if (TryComp<PullableComponent>(uid, out var pullable))
            _pulling.TryStopPull(uid, pullable, user: uid);
        // Arcane-Edit-End
    }
}

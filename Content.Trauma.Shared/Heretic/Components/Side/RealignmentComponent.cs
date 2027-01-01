// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Movement.Systems; // Arcane

namespace Content.Trauma.Shared.Heretic.Components.Side;

[RegisterComponent, NetworkedComponent]
public sealed partial class RealignmentComponent : Component
{
    [DataField]
    public EntProtoId RealignmentStatus = "RealignmentStatusEffect";

    [DataField]
    public List<EntProtoId> RemovedEffects = new()
    {
       "StatusEffectStunned",
       "StatusEffectForcedSleeping",
       "StatusEffectDrowsiness",
       MovementModStatusSystem.LinkedElectrodeSlowdown, // Arcane
    };
}

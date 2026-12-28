using Content.Shared.Wieldable;
using Robust.Shared.GameStates;
// Arcane-Start
using Content.Trauma.Common.Weapons.AmmoSelector;
using Robust.Shared.Prototypes;
// Arcane-End

namespace Content.Shared.Movement.Components;

/// <summary>
/// Indicates that this item requires wielding for the cursor offset effect to be active.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(SharedWieldableSystem))]
public sealed partial class CursorOffsetRequiresWieldComponent : Component
{
    // Arcane-Start
    /// <summary>When set, only this ammo mode activates the wielded cursor scope.</summary>
    [DataField]
    public ProtoId<SelectableAmmoPrototype>? RequiredAmmoMode;
    // Arcane-End
}

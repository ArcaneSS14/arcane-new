// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Common.Weapons.AmmoSelector;

[Serializable, NetSerializable]
public sealed class AmmoSelectedMessage(ProtoId<SelectableAmmoPrototype> protoId) : BoundUserInterfaceMessage
{
    public ProtoId<SelectableAmmoPrototype> ProtoId { get; } = protoId;
}

[Serializable, NetSerializable]
public enum AmmoSelectorUiKey : byte
{
    Key
}

// Arcane-Start
/// <summary>
/// Raised before a different ammunition mode is selected.
/// </summary>
[ByRefEvent]
public record struct AmmoModeChangingEvent(
    ProtoId<SelectableAmmoPrototype>? Previous,
    ProtoId<SelectableAmmoPrototype> Selected,
    bool Cancelled = false);

/// <summary>
/// Raised after a different ammunition mode has been applied.
/// </summary>
[ByRefEvent]
public record struct AmmoModeChangedEvent(
    ProtoId<SelectableAmmoPrototype>? Previous,
    ProtoId<SelectableAmmoPrototype> Selected);

/// <summary>
/// Raised after applying the selector snapshot, to restore mode-specific local state without replaying a switch.
/// </summary>
[ByRefEvent]
public readonly record struct AmmoModeStateAppliedEvent(ProtoId<SelectableAmmoPrototype> Selected);
// Arcane-End

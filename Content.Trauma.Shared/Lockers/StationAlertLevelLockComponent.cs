// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.AlertLevel;
using Content.Shared.Access; // Arcane

namespace Content.Trauma.Shared.Lockers;

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState]
public sealed partial class StationAlertLevelLockComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    [DataField, AutoNetworkedField]
    public bool Locked = true;

    [DataField]
    public HashSet<ProtoId<AlertLevelPrototype>> LockedAlertLevels = new();

    // Arcane-Start
    /// <summary>
    /// Access tags that allow an unlock to proceed while the station alert level blocks it.
    /// The ordinary access reader still applies.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<AccessLevelPrototype>> BypassAccess = new();
    // Arcane-End

    [DataField, AutoNetworkedField]
    public EntityUid? StationId;
}

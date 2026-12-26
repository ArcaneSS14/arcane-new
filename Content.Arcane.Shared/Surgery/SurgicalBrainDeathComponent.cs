// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Surgery;

/// <summary>A body whose installed brain has died and must be treated before revival.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SurgicalBrainDeathComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Brain;
}

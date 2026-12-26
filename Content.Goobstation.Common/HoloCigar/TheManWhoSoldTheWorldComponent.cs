// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;

namespace Content.Goobstation.Common.HoloCigar;

/// <summary>
/// This is used to identify a Holo Cigar User
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class TheManWhoSoldTheWorldComponent : Component
{
    [DataField]
    public EntityUid? HoloCigarEntity = null;

    // Disabled during shutdown before held guns refresh their modifiers.
    public bool Active = true;

    [DataField]
    public SoundSpecifier DeathAudio = new SoundPathSpecifier("/Audio/_Goobstation/Items/TheManWhoSoldTheWorld/ouchies.ogg");
}

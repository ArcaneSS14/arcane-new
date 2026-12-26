// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Shared.Knockdown;

[RegisterComponent]
public sealed partial class KnockdownOnCollideComponent : Component
{
    [DataField]
    public bool DropItems = false;

    // Arcane-Start
    /// <summary>
    /// Limit the effect to crawlers and use their normal knockdown duration.
    /// </summary>
    [DataField]
    public bool UseCrawlerDuration;
    // Arcane-End
}

using Content.Shared.Whitelist;

namespace Content.Trauma.Shared.Body.Chips;

[RegisterComponent, NetworkedComponent]
public sealed partial class ChipContainerAccessLockComponent : Component
{
    [DataField] public bool AllowExternalInsertion;
    [DataField] public bool AllowExternalRemoval;
    [DataField] public EntityWhitelist? BypassWhitelist;
}

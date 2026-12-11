using Content.Shared.Whitelist;

namespace Content.Shared.Store.Components;

public sealed partial class StoreComponent
{
    /// <summary>
    /// Optional restriction on the body using this store, independent of the mind that owns it.
    /// </summary>
    [DataField]
    public EntityWhitelist? BuyerWhitelist;
}

using Content.Shared.Store.Components;
using Content.Shared.Whitelist;

namespace Content.Shared.Store;

public abstract partial class SharedStoreSystem
{
    [Dependency] private EntityWhitelistSystem _buyerWhitelist = default!;

    protected bool PassesBuyerWhitelist(StoreComponent component, EntityUid buyer)
        => _buyerWhitelist.IsWhitelistPassOrNull(component.BuyerWhitelist, buyer);
}

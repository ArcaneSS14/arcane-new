using Content.Shared.Store.Components;
using Content.Shared.UserInterface;

namespace Content.Client.Store;

public sealed partial class StoreSystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StoreComponent, ActivatableUIOpenAttemptEvent>(OnStoreOpenAttempt);
    }

    private void OnStoreOpenAttempt(EntityUid uid, StoreComponent component, ActivatableUIOpenAttemptEvent args)
    {
        if (!PassesBuyerWhitelist(component, args.User))
            args.Cancel();
    }
}

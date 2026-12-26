namespace Content.Arcane.Server.Vending;

/// <summary>
/// Server-only recipient of the machine's currently accepted order.
/// </summary>
[RegisterComponent, Access(typeof(VendingDeliverySystem))]
public sealed partial class PendingVendingDeliveryComponent : Component
{
    public EntityUid? Buyer;
}

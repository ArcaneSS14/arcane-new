using Robust.Shared.Network;

namespace Content.Shared.UserInterface;

public sealed partial class ActivatableUISystem
{
    [Dependency] private INetManager _netManager = default!;

    private bool WaitForServerOpen(ActivatableUIComponent component)
        => component.ServerAuthoritativeOpen && _netManager.IsClient;
}

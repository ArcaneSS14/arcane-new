namespace Content.Shared.UserInterface;

public sealed partial class ActivatableUIComponent
{
    /// <summary>
    /// Opens this interface on server approval rather than during predicted activation.
    /// </summary>
    [DataField]
    public bool ServerAuthoritativeOpen;
}

namespace Content.Client.PDA;

public sealed partial class PdaBoundUserInterface
{
    /// <inheritdoc />
    public override void Update()
    {
        base.Update();

        if (_menu is { Disposed: false } menu)
            menu.RefreshSpyUplinkButton();
    }
}

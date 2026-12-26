namespace Content.Client.Administration.UI.CustomControls;

public partial class CommandButton
{
    private bool _dangerous; // Arcane

    [ViewVariables(VVAccess.ReadWrite)]
    // Arcane-Edit-Start: XAML sets Dangerous after the constructor, so refresh confirmation here as well.
    public bool Dangerous
    {
        get => _dangerous;
        set
        {
            _dangerous = value;
            UpdateConfirmTime();
        }
    }
    // Arcane-Edit-End

    private void UpdateConfirmTime()
    {
        ResetTime = Dangerous
            ? TimeSpan.FromSeconds(2)
            : TimeSpan.Zero;
    }
}

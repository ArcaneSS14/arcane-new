namespace Content.Client._Arcane.PDA;

/// <summary>
/// A PDA app that rearranges its content in response to handset orientation or screen width.
/// </summary>
public interface IPdaLayoutAware
{
    /// <summary>
    /// Updates the existing control tree for the available screen width in UI units.
    /// </summary>
    void ApplyPdaLayout(bool landscape, float width);
}

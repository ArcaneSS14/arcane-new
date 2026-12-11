namespace Content.Arcane.Server.PdaMessenger;

/// <summary>
/// Assigns a stable messenger user ID to an ID card so its conversations follow the card between PDAs.
/// </summary>
[RegisterComponent, Access(typeof(PdaMessengerCartridgeSystem))]
public sealed partial class PdaMessengerIdComponent : Component
{
    /// <summary>
    /// Persistent per-round messenger identifier assigned during map initialization unless preset in YAML.
    /// </summary>
    [DataField]
    public string? UserId;

    /// <summary>
    /// Whether this ID card is shown in the station messenger contact directory.
    /// </summary>
    [DataField]
    public bool Listed = true;
}

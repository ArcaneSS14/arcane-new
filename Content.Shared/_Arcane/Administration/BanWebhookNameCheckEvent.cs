namespace Content.Shared._Arcane.Administration;

/// <summary>
/// Lets the owning chat filter validate a webhook name without a reverse server-project reference.
/// </summary>
[ByRefEvent]
public struct BanWebhookNameCheckEvent(string name)
{
    public readonly string Name = name;
    public bool Allowed = true;
}

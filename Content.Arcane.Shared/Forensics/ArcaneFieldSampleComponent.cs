namespace Content.Arcane.Shared.Forensics;

/// <summary>The physical type of collector, also used for client-side slot whitelists.</summary>
[RegisterComponent]
public sealed partial class ArcaneFieldSampleComponent : Component
{
    [DataField(required: true)]
    public ForensicSourceKind Kind;

    [DataField]
    public TimeSpan CollectionDelay = TimeSpan.FromSeconds(2);
}

using Content.Shared.DoAfter;

namespace Content.Arcane.Server.Forensics;

/// <summary>The findings of a collected sample stay on the server until an instrument reads them.</summary>
[RegisterComponent]
public sealed partial class ArcaneCollectedSampleComponent : Component
{
    public ForensicScanEntry Sample = default!;
    public bool Analyzed;
}

[RegisterComponent]
public sealed partial class ArcaneForensicOriginComponent : Component
{
    public int Id;
}

[RegisterComponent]
public sealed partial class ArcaneForensicMicroscopeComponent : Component
{
    public const string SampleSlot = "forensic_sample";

    [DataField]
    public TimeSpan AnalyzeDelay = TimeSpan.FromSeconds(3);

    public DoAfterId? Operation;
    public EntityUid? MeasuredSample;
    public bool Analyzing => Operation != null;
}

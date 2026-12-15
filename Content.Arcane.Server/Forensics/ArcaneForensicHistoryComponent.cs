using Content.Arcane.Shared.Forensics;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Forensics;

/// <summary>Reports and open viewers for one instrument. Not a replicated component.</summary>
[RegisterComponent]
public sealed partial class ArcaneForensicHistoryComponent : Component
{
    [DataField]
    public EntProtoId ReportPrototype = "ForensicReportPaper";

    [DataField]
    public TimeSpan PrintCooldown = TimeSpan.FromSeconds(5);

    [DataField]
    public bool AnalyzeSamples;

    public readonly List<ForensicScanEntry> Entries = [];
    public readonly Dictionary<EntityUid, ForensicHistoryViewer> Viewers = [];
    public int Version;
    public int LastEntry;
    public TimeSpan PrintReadyAt;
}

public sealed record ForensicScanEntry(ForensicScanSummary Summary, string[] Fingerprints,
    string[] Fibers, (string Dna, TimeSpan Timestamp)[] Dna, string[] Residues, TimeSpan MeasuredAt);

public sealed class ForensicHistoryViewer
{
    public int Selected;
    public TimeSpan NextRequest;
    public TimeSpan NextSync;
}

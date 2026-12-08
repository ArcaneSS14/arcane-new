// Arcane-Start
using Robust.Shared.Serialization;

namespace Content.Shared.MedicalScanner;

/// <summary>
/// Requests a paper report for the handheld analyzer's current scan.
/// </summary>
[Serializable, NetSerializable]
public sealed class HealthAnalyzerPrintReportMessage : BoundUserInterfaceMessage;
// Arcane-End

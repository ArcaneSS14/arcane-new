// Arcane-Start
namespace Content.Server.GameTicking.Events;

/// <summary>
/// Separates the population used by game rules from the population reported by server status.
/// </summary>
[ByRefEvent]
public struct GetAdmittedPlayerCountEvent(int count)
{
    public int Count = count;
    public int ReportedCount = count;
    public int? ReportedNonAdminCount;
}
// Arcane-End

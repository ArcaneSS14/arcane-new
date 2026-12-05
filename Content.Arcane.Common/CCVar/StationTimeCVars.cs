using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    public static readonly CVarDef<int> StationTimeOffsetYears =
        CVarDef.Create("time.station_year_offset", 540, CVar.REPLICATED);

    public static readonly CVarDef<int> StationTimeStaticYear =
        CVarDef.Create("time.station_static_year", 2565, CVar.REPLICATED);

    public static readonly CVarDef<bool> StationTimeUseStaticYear =
        CVarDef.Create("time.station_use_static_year", false, CVar.REPLICATED);
}

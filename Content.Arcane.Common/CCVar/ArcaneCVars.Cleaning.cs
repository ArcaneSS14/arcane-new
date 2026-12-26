using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    public static readonly CVarDef<bool> AutoCleaningEnabled =
        CVarDef.Create("optimization.auto_cleaning", false, CVar.SERVERONLY);

    public static readonly CVarDef<string> AutoCleaningPreset =
        CVarDef.Create("optimization.auto_cleaning_preset", "ArcaneFloorCleanup", CVar.SERVERONLY);
}

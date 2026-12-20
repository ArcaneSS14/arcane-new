using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    /// <summary>Earliest first Secret+ event, in seconds before event-speed scaling.</summary>
    public static readonly CVarDef<float> SecretPlusFirstEventDelay =
        CVarDef.Create("gamedirector.minimumtimeuntilfirstevent", 300f, CVar.SERVERONLY);

    /// <summary>Multiplier for Secret+ roundstart antagonist budget.</summary>
    public static readonly CVarDef<float> SecretPlusRoundstartChaosMultiplier =
        CVarDef.Create("gamedirector.roundstart_chaos_score_multiplier", 1f, CVar.SERVERONLY);
}

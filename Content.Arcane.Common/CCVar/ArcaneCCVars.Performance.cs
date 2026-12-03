using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCCVars
{
    /// <summary>
    /// Compiles entity component copy delegates during client startup instead of on first use in a round.
    /// Off by default because enabling this adds work to startup.
    /// </summary>
    public static readonly CVarDef<bool> ComponentCopyWarmup =
        CVarDef.Create("content.component_copy_warmup", false, CVar.CLIENTONLY);
}

using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    /// <summary>
    ///     Shows the role introduction after a normal or late-join crew spawn.
    /// </summary>
    public static readonly CVarDef<bool> RoundIntro =
        CVarDef.Create("game.round_intro", true, CVar.SERVER | CVar.REPLICATED);
}

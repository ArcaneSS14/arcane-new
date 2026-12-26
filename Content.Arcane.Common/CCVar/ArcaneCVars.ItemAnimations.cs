using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    public static readonly CVarDef<bool> ItemAnimations =
        CVarDef.Create("visuals.item_animations", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> InteractionFeedback =
        CVarDef.Create("visuals.interaction_feedback", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}

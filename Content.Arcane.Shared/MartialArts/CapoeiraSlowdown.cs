using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Applies the legacy capoeira slowdown, with strength and duration determined by combo power.
/// </summary>
public sealed partial class CapoeiraSlowdown : EntityEffectBase<CapoeiraSlowdown>
{
    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(2);

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}

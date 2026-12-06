using Robust.Shared.GameStates;

namespace Content.Trauma.Shared.Heretic.Rituals;

[RegisterComponent, NetworkedComponent]
public sealed partial class HereticSacrificedComponent : Component;

public abstract partial class SharedHereticRitualSystem
{
    protected virtual void RelocateSacrifice(EntityUid victim, HashSet<EntProtoId> areas)
    {
    }
}

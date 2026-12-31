using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Preferences.Loadouts.Effects;

public sealed partial class PointsCostLoadoutEffect : LoadoutEffect
{
    [DataField(required: true)]
    public int Cost = 1;

    // Arcane-Start
    public override bool CanBecomeSelectable(HumanoidCharacterProfile profile, RoleLoadout loadout, LoadoutPrototype proto, ICommonSession? session, IDependencyCollection collection)
    {
        var protoManager = collection.Resolve<IPrototypeManager>();
        return !protoManager.TryIndex(loadout.Role, out var roleProto) || CanAfford(roleProto.Points);
    }

    private bool CanAfford(int? points) => points == null || points.Value > Cost;
    // Arcane-End

    public override bool Validate(
        HumanoidCharacterProfile profile,
        RoleLoadout loadout,
        LoadoutPrototype proto, // Arcane
        ICommonSession? session,
        IDependencyCollection collection,
        [NotNullWhen(false)] out FormattedMessage? reason)
    {
        reason = null;
        var protoManager = collection.Resolve<IPrototypeManager>();

        if (!protoManager.TryIndex(loadout.Role, out var roleProto) || roleProto.Points == null)
        {
            return true;
        }

        if (!CanAfford(loadout.Points)) // Arcane-Edit: Reuse the cost predicate.
        {
            reason = FormattedMessage.FromUnformatted("loadout-group-points-insufficient");
            return false;
        }

        return true;
    }

    public override void Apply(RoleLoadout loadout)
    {
        loadout.Points -= Cost;
    }
}

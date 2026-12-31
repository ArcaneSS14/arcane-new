using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Preferences.Loadouts.Effects;

/// <summary>
/// Uses a <see cref="LoadoutEffectGroupPrototype"/> prototype as a singular effect that can be re-used.
/// </summary>
public sealed partial class GroupLoadoutEffect : LoadoutEffect
{
    [DataField(required: true)]
    public ProtoId<LoadoutEffectGroupPrototype> Proto;

    // Arcane-Start
    public override bool IsVisible(HumanoidCharacterProfile profile, IPrototypeManager prototypes)
    {
        foreach (var effect in prototypes.Index(Proto).Effects)
        {
            if (!effect.IsVisible(profile, prototypes))
                return false;
        }

        return true;
    }

    public override bool CanBecomeSelectable(HumanoidCharacterProfile profile, RoleLoadout loadout, LoadoutPrototype proto, ICommonSession? session, IDependencyCollection collection)
    {
        var effects = collection.Resolve<IPrototypeManager>().Index(Proto).Effects;
        foreach (var effect in effects)
        {
            if (!effect.CanBecomeSelectable(profile, loadout, proto, session, collection))
                return false;
        }

        return true;
    }
    // Arcane-End

    public override bool Validate(HumanoidCharacterProfile profile, RoleLoadout loadout, LoadoutPrototype proto, ICommonSession? session, IDependencyCollection collection, [NotNullWhen(false)] out FormattedMessage? reason) // Arcane-Edit: added proto
    {
        var effectsProto = collection.Resolve<IPrototypeManager>().Index(Proto);

        var reasons = new List<string>();
        foreach (var effect in effectsProto.Effects)
        {
            if (effect.Validate(profile, loadout, proto, session, collection, out reason)) // Arcane-Edit: added proto
                continue;

            reasons.Add(reason.ToMarkup());
        }

        reason = reasons.Count == 0 ? null : FormattedMessage.FromMarkupOrThrow(string.Join('\n', reasons));
        return reason == null;
    }
}

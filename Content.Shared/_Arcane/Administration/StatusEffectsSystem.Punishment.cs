namespace Content.Shared.StatusEffect;

public sealed partial class StatusEffectsSystem
{
    /// <summary>
    /// Transfers cleanup of an existing component to its active status when another source stops supplying it.
    /// </summary>
    public bool TryAdoptStatusComponent<T>(EntityUid uid, string key) where T : IComponent, new()
    {
        if (!TryComp<StatusEffectsComponent>(uid, out var status) ||
            !status.ActiveEffects.TryGetValue(key, out var effect) || !HasComp<T>(uid))
            return false;

        var name = Factory.GetComponentName<T>();
        if (effect.RelevantComponent != null && effect.RelevantComponent != name)
            return false;

        effect.RelevantComponent = name;
        Dirty(uid, status);
        return true;
    }
}

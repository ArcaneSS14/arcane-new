namespace Content.Shared.StatusEffect;

public sealed partial class StatusEffectsSystem
{
    /// <summary>
    /// Whether this status, rather than a pre-existing body effect, supplied the component.
    /// </summary>
    public bool OwnsStatusComponent<T>(EntityUid uid, string key, StatusEffectsComponent? status = null)
        where T : IComponent, new()
    {
        return Resolve(uid, ref status, false) && status.ActiveEffects.TryGetValue(key, out var effect) &&
            effect.RelevantComponent == Factory.GetComponentName<T>();
    }

    /// <summary>
    /// Keeps the status and its timer but leaves component removal to its new owner.
    /// </summary>
    public void RelinquishStatusComponent<T>(EntityUid uid, string key) where T : IComponent, new()
    {
        if (!TryComp<StatusEffectsComponent>(uid, out var status) || !OwnsStatusComponent<T>(uid, key, status))
            return;

        status.ActiveEffects[key].RelevantComponent = null;
        Dirty(uid, status);
    }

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

namespace Content.Medical.Shared.Body;

public sealed partial class BodyPartSystem
{
    [SubscribeLocalEvent]
    private void OnAdditionalOrganSlotsStartup(Entity<AdditionalOrganSlotsComponent> ent, ref ComponentStartup args)
    {
        foreach (var category in ent.Comp.Slots)
            TryAddSlot(ent.Owner, category);
    }
}

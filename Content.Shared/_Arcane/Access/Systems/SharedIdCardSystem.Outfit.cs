using Content.Shared.Access.Components;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedIdCardSystem
{
    /// <summary>
    /// Changes the title source without comparing translated text. The outfit editor validates literal titles before applying them.
    /// </summary>
    public void SetOutfitJobTitle(Entity<IdCardComponent> card, LocId? jobTitle, string? customTitle)
    {
        if (card.Comp.JobTitle == jobTitle && card.Comp.CustomJobTitle == customTitle)
            return;

        card.Comp.JobTitle = jobTitle;
        card.Comp.LocalizedJobTitle = customTitle;
        Dirty(card);
        UpdateEntityName(card, card.Comp);
    }
}

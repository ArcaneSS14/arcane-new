using System.Linq;
using Content.Server.Access.Components;
using Content.Server.Access.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    [Dependency] private IConfigurationManager _config = default!;

    private OutfitPdaCard? InspectPdaCard(EntityUid target, string pda, bool worn)
    {
        if (pda is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength })
            return null;

        var accessSystem = _entities.System<AccessSystem>();
        var name = _entities.GetComponent<MetaDataComponent>(target).EntityName;
        if (worn)
        {
            if (!TryFindPdaCard(target, pda, out var live))
                return null;

            return new(pda, _entities.GetNetEntity(live.Owner), live.Comp.FullName ?? string.Empty,
                live.Comp.LocalizedJobTitle ?? string.Empty, live.Comp.JobPrototype,
                accessSystem.TryGetTags(live.Owner)?.ToArray() ?? [], live.Comp.FullName == name, live.Comp.JobIcon);
        }

        if (!_prototypes.TryIndex<EntityPrototype>(pda, out var prototype) || prototype.Abstract ||
            !TryGetCardPrototype(prototype, out var card) ||
            !card.TryComp<IdCardComponent>(out var id, _components) ||
            !card.TryComp<AccessComponent>(out var access, _components))
            return null;

        var tags = new HashSet<ProtoId<AccessLevelPrototype>>(access.Tags);
        var title = id.LocalizedJobTitle ?? string.Empty;
        var jobId = id.JobPrototype;
        var cardIcon = id.JobIcon;
        if (card.TryComp<PresetIdCardComponent>(out var preset, _components) &&
            _prototypes.TryIndex(preset.JobName, out var job))
        {
            jobId = job.ID;
            cardIcon = job.Icon;
            title = job.LocalizedName;
            tags = new(job.Access);
            foreach (var group in job.AccessGroups)
            {
                if (_prototypes.TryIndex(group, out var source))
                    tags.UnionWith(source.Tags);
            }
        }

        return new(pda, null, name, title, jobId, tags.ToArray(), UseCharacterName: true, Icon: cardIcon);
    }

    private bool ValidateCardEdit(EntityUid target, OutfitPdaCard? edit, OutfitItemSelection[] items, StartingGearPrototype? preset)
    {
        if (edit == null)
            return true;

        if (edit.Pda is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
            edit.FullName == null || edit.FullName.Length > _config.GetCVar(CCVars.MaxNameLength) ||
            edit.JobTitle == null || edit.JobTitle.Length > _config.GetCVar(CCVars.MaxIdJobLength) ||
            edit.FullName.Any(char.IsControl) || edit.JobTitle.Any(char.IsControl) ||
            edit.Access is not { Length: <= 256 } ||
            edit.Access.Distinct().Count() != edit.Access.Length ||
            edit.Access.Any(tag => tag.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex(tag, out var access) || !access.CanAddToIdCard) ||
            edit.Job is { } job && (job.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex(job, out _)) ||
            edit.Icon is { } icon && (icon.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex(icon, out var iconPrototype) || iconPrototype.Abstract))
            return false;

        foreach (var item in items)
        {
            if (item.Hand || item.Slot != "id")
                continue;

            return edit.LiveCard == null && item.Prototype == edit.Pda && InspectPdaCard(target, edit.Pda, false) != null;
        }

        if (preset != null)
            return edit.LiveCard == null && preset.Equipment.TryGetValue("id", out var presetPda) && presetPda.Id == edit.Pda &&
                   InspectPdaCard(target, edit.Pda, false) != null;

        return edit.LiveCard is { } original && TryFindPdaCard(target, edit.Pda, out var card) &&
               _entities.GetNetEntity(card.Owner) == original;
    }

    private bool ApplyCardEdit(EntityUid target, OutfitPdaCard? edit)
    {
        if (edit == null)
            return true;

        if (!TryFindPdaCard(target, edit.Pda, out var card) ||
            edit.LiveCard is { } original && _entities.GetNetEntity(card.Owner) != original)
            return false;

        var access = _entities.System<AccessSystem>();
        var old = access.TryGetTags(card.Owner) ?? [];
        var retained = old.Where(tag => !_prototypes.TryIndex(tag, out var level) || !level.CanAddToIdCard);
        var tags = retained.Concat(edit.Access).ToArray();
        if (!access.TrySetTags(card.Owner, tags))
            return false;

        var cards = _entities.System<IdCardSystem>();
        cards.TryChangeFullName(card.Owner, edit.UseCharacterName
            ? _entities.GetComponent<MetaDataComponent>(target).EntityName
            : edit.FullName);
        cards.TryChangeJobTitle(card.Owner, edit.JobTitle);
        if (edit.Job is { } jobId && _prototypes.TryIndex(jobId, out var job))
        {
            card.Comp.JobPrototype = jobId;
            cards.TryChangeJobDepartment(card.Owner, job);
            if (edit.Icon == null && _prototypes.TryIndex(job.Icon, out var roleIcon))
                cards.TryChangeJobIcon(card.Owner, roleIcon);
        }

        if (edit.Icon is { } icon && _prototypes.TryIndex(icon, out var selectedIcon))
            cards.TryChangeJobIcon(card.Owner, selectedIcon);

        _logs.Add(LogType.AdminCommands, LogImpact.Medium,
            $"Admin {Player.Name} edited the ID card of {_entities.ToPrettyString(target)}: {string.Join(", ", edit.Access)}");
        return true;
    }

    private bool TryGetCardPrototype(EntityPrototype item, out EntityPrototype card)
    {
        if (item.TryComp<PdaComponent>(out var pda, _components) && _prototypes.TryIndex(pda.IdCard, out var stored))
        {
            card = stored;
            return true;
        }

        card = item;
        return item.TryComp<IdCardComponent>(out _, _components);
    }

    private bool TryFindPdaCard(EntityUid target, string prototype, out Entity<IdCardComponent> card)
    {
        card = default;
        return _entities.System<InventorySystem>().TryGetSlotEntity(target, "id", out var item) &&
               _entities.TryGetComponent<MetaDataComponent>(item, out var metadata) &&
               metadata.EntityPrototype?.ID == prototype &&
               _entities.System<IdCardSystem>().TryGetIdCard(item!.Value, out card) &&
               _entities.HasComponent<AccessComponent>(card.Owner);
    }
}

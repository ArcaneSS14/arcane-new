using System.Linq;
using Content.Server.Access.Components;
using Content.Server.Access.Systems;
using Content.Server.PDA;
using Content.Server.Station.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Content.Shared.StatusIcon;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    [Dependency] private IConfigurationManager _config = default!;

    private OutfitPdaCard? _liveCardSnapshot;
    private uint _liveCardRevision;

    internal OutfitPdaCard? InspectPdaCard(EntityUid target, string pda, bool worn)
    {
        if (pda is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength })
            return null;

        var name = _entities.GetComponent<MetaDataComponent>(target).EntityName;
        if (worn)
        {
            var snapshot = ReadLiveCard(target, pda);
            if (snapshot != null && _liveCardSnapshot is { } previous && SameCardSnapshot(previous, snapshot))
                return previous;

            _liveCardSnapshot = snapshot == null ? null : snapshot with { LiveRevision = ++_liveCardRevision };
            return _liveCardSnapshot;
        }

        if (!_prototypes.TryIndex<EntityPrototype>(pda, out var prototype) || prototype.Abstract ||
            !TryGetCardPrototype(prototype, out var card) ||
            !card.TryComp<IdCardComponent>(out var id, _components) ||
            !card.TryComp<AccessComponent>(out var access, _components))
            return null;

        var tags = new HashSet<ProtoId<AccessLevelPrototype>>(access.Tags);
        AddGroups(tags, access.Groups);
        var title = id.LocalizedJobTitle ?? string.Empty;
        var jobId = id.JobPrototype;
        var titleKey = id.CustomJobTitle == null ? id.JobTitle : null;
        var cardIcon = id.JobIcon;
        if (card.TryComp<PresetIdCardComponent>(out var preset, _components) &&
            _prototypes.TryIndex(preset.JobName, out var job))
        {
            jobId = job.ID;
            cardIcon = job.Icon;
            titleKey = job.Name;
            tags = new(job.Access);
            AddGroups(tags, job.AccessGroups);
            var station = _entities.System<ServerStationSystem>().GetOwningStation(target);
            if (_entities.TryGetComponent<StationJobsComponent>(station, out var jobs) && jobs.ExtendedAccess)
            {
                tags.UnionWith(job.ExtendedAccess);
                AddGroups(tags, job.ExtendedAccessGroups);
            }
        }

        return new(pda, null, name, titleKey != null ? string.Empty : title, jobId, tags.ToArray(),
            UseCharacterName: true, Icon: cardIcon, UseJobTitle: titleKey != null, JobTitleKey: titleKey);
    }

    private OutfitPdaCard? ReadLiveCard(EntityUid target, string pda)
    {
        if (!TryFindPdaCard(target, pda, out var live))
            return null;

        var access = _entities.System<AccessSystem>().TryGetTags(live.Owner)?.ToArray() ?? [];
        var name = _entities.GetComponent<MetaDataComponent>(target).EntityName;
        var titleKey = live.Comp.CustomJobTitle == null ? live.Comp.JobTitle : null;
        return new(pda, _entities.GetNetEntity(live.Owner), live.Comp.FullName ?? string.Empty,
            live.Comp.CustomJobTitle ?? string.Empty, live.Comp.JobPrototype,
            access, live.Comp.FullName == name, live.Comp.JobIcon,
            UseJobTitle: titleKey != null, JobTitleKey: titleKey);
    }

    private bool MatchesLiveCardSnapshot(EntityUid target, OutfitPdaCard edit)
    {
        return _liveCardSnapshot is { } expected && expected.Pda == edit.Pda &&
               expected.LiveCard == edit.LiveCard && expected.LiveRevision == edit.LiveRevision &&
               ReadLiveCard(target, edit.Pda) is { } current && SameCardSnapshot(expected, current);
    }

    private static bool SameCardSnapshot(OutfitPdaCard expected, OutfitPdaCard current)
    {
        // Access order is immaterial; compare the authoritative old and current sets, not the submitted edit.
        return current.Pda == expected.Pda && current.LiveCard == expected.LiveCard &&
               current.FullName == expected.FullName && current.JobTitle == expected.JobTitle &&
               current.JobTitleKey == expected.JobTitleKey && current.Job == expected.Job && current.Icon == expected.Icon &&
               current.Access.Length == expected.Access.Length && expected.Access.ToHashSet().SetEquals(current.Access);
    }

    private bool ValidateJobTitleSource(OutfitPdaCard edit, OutfitPdaCard original)
    {
        if (!edit.UseJobTitle)
            return true;

        // Only use localization keys already owned by the original card or the selected job prototype.
        if (edit.JobTitleKey is { } key && original.JobTitleKey == key && original.Job == edit.Job)
            return true;

        return edit.Job is { } id && _prototypes.TryIndex(id, out var job) &&
               (edit.JobTitleKey == null || edit.JobTitleKey == job.Name);
    }

    private void AddGroups(HashSet<ProtoId<AccessLevelPrototype>> tags, IEnumerable<ProtoId<AccessGroupPrototype>> groups)
    {
        foreach (var group in groups)
        {
            if (_prototypes.TryIndex(group, out var source))
                tags.UnionWith(source.Tags);
        }
    }

    private HumanoidCharacterProfile GetOutfitProfile(EntityUid target)
    {
        if (!_entities.TryGetComponent<HumanoidProfileComponent>(target, out var profile))
            return HumanoidCharacterProfile.DefaultWithSpecies();

        return _entities.System<HumanoidProfileSystem>().CreateProfile((target, profile)) ??
               HumanoidCharacterProfile.DefaultWithSpecies(profile.Species, profile.Sex);
    }

    private string CardName(EntityUid target, OutfitPdaCard edit) =>
        (edit.UseCharacterName ? _entities.GetComponent<MetaDataComponent>(target).EntityName : edit.FullName).Trim();

    private bool ValidateCardEdit(EntityUid target, OutfitPdaCard? edit, IEnumerable<OutfitItemSelection> items,
        bool preset, out OutfitEditorError? error)
    {
        error = null;
        if (edit == null)
            return true;

        if (edit.Pda is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
            !edit.UseCharacterName && (edit.FullName == null || edit.FullName.Any(char.IsControl)) ||
            !edit.UseJobTitle && (edit.JobTitle == null || edit.JobTitle.Any(char.IsControl) ||
                edit.JobTitle.Trim().Length > _config.GetCVar(CCVars.MaxIdJobLength)) ||
            edit.Access is not { Length: <= 256 } ||
            edit.Access.Distinct().Count() != edit.Access.Length ||
            edit.Access.Any(tag => tag.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex(tag, out var access) || !access.CanAddToIdCard) ||
            edit.Job is { } job && (job.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex(job, out _)) ||
            edit.Icon is { } icon && (icon.Id is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex(icon, out var iconPrototype) || iconPrototype.Abstract))
            return false;

        if (CardName(target, edit).Length > _config.GetCVar(CCVars.MaxNameLength))
        {
            error = OutfitEditorError.CardNameTooLong;
            return false;
        }

        foreach (var item in items)
        {
            if (item.Hand || item.Slot != "id")
                continue;

            return edit.LiveCard == null && item.Prototype == edit.Pda &&
                   InspectPdaCard(target, edit.Pda, false) is { } original && ValidateJobTitleSource(edit, original);
        }

        if (preset)
            return false;

        if (edit.LiveCard != null && MatchesLiveCardSnapshot(target, edit))
            return ValidateJobTitleSource(edit, _liveCardSnapshot!);

        error = OutfitEditorError.StaleCard;
        return false;
    }

    private bool ApplyCardEdit(EntityUid target, OutfitPdaCard? edit, Dictionary<string, EntityUid> issued)
    {
        if (edit == null)
            return true;

        // Edit that particular new PDA even when it could not be worn. Never retarget the old card.
        EntityUid? holder;
        if (issued.TryGetValue("id", out var newHolder))
            holder = newHolder;
        else if (!_entities.System<InventorySystem>().TryGetSlotEntity(target, "id", out holder))
            return false;
        if (!TryReadCard(holder.Value, edit.Pda, out var card) ||
            edit.LiveCard != null && !MatchesLiveCardSnapshot(target, edit))
            return false;

        var access = _entities.System<AccessSystem>();
        var old = access.TryGetTags(card.Owner) ?? [];
        var retained = old.Where(tag => !_prototypes.TryIndex(tag, out var level) || !level.CanAddToIdCard);
        var tags = retained.Concat(edit.Access).ToArray();
        if (!access.TrySetTags(card.Owner, tags))
            return false;

        var cards = _entities.System<IdCardSystem>();
        cards.TryChangeFullName(card.Owner, CardName(target, edit));
        JobPrototype? job = null;
        if (edit.Job is { } jobId && _prototypes.TryIndex(jobId, out job))
        {
            cards.TryChangeJobPrototype(card.Owner, jobId, card.Comp);
            cards.TryChangeJobDepartment(card.Owner, job);
            if (edit.Icon == null && _prototypes.TryIndex(job.Icon, out var roleIcon))
                cards.TryChangeJobIcon(card.Owner, roleIcon);
        }

        var customTitle = edit.UseJobTitle || string.IsNullOrWhiteSpace(edit.JobTitle) ? null : edit.JobTitle.Trim();
        cards.SetOutfitJobTitle(card, edit.UseJobTitle ? edit.JobTitleKey ?? job?.Name : null, customTitle);

        if (edit.Icon is { } icon && _prototypes.TryIndex(icon, out var selectedIcon))
            cards.TryChangeJobIcon(card.Owner, selectedIcon);

        if (_entities.TryGetComponent<PdaComponent>(holder, out var pda) && pda.ContainedId == card.Owner)
        {
            // Mirror native ID insertion without changing the PDA's independent owner-entity binding.
            pda.OwnerName = card.Comp.FullName;
            _entities.System<PdaSystem>().UpdatePdaUi(holder.Value, pda);
        }

        _logs.Add(LogType.AdminCommands, LogImpact.Medium,
            $"Admin {Player.Name} edited {_entities.ToPrettyString(card.Owner)} on {_entities.ToPrettyString(target)}: " +
            $"name={card.Comp.FullName}, title={card.Comp.LocalizedJobTitle}, job={card.Comp.JobPrototype}, " +
            $"icon={card.Comp.JobIcon}, access=[{string.Join(", ", tags)}]");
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
               TryReadCard(item.Value, prototype, out card);
    }

    private bool TryReadCard(EntityUid item, string prototype, out Entity<IdCardComponent> card)
    {
        card = default;
        return _entities.TryGetComponent<MetaDataComponent>(item, out var metadata) &&
               metadata.EntityPrototype?.ID == prototype &&
               _entities.System<IdCardSystem>().TryGetIdCard(item, out card) &&
               _entities.HasComponent<AccessComponent>(card.Owner);
    }
}

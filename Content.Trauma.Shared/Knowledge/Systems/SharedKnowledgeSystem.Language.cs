// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Trauma.Common.Chat;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Shared.Language.Components;
using Content.Trauma.Shared.Language.Events;
using Content.Trauma.Shared.Language.Systems;
// Arcane-Start
using Content.Medical.Common.Body;
using Content.Shared.Humanoid;
using Content.Trauma.Common.Language.Systems;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public abstract partial class SharedKnowledgeSystem
{
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private EntityQuery<LanguageKnowledgeComponent> _langQuery = default!;

    private void InitializeLanguage()
    {
        SubscribeLocalEvent<LanguageKnowledgeComponent, MapInitEvent>(OnLanguageInit,
            after: [ typeof(InitialBodySystem) ]); // great engine
        SubscribeLocalEvent<LanguageSpeakerComponent, MapInitEvent>(OnSpeakerMapInit,
            after: [ typeof(InitialBodySystem) ]);
        SubscribeLocalEvent<LanguageSpeakerComponent, BodyInitEvent>(OnSpeakerBodyInit); // Arcane
    }

    private void OnLanguageInit(Entity<LanguageKnowledgeComponent> ent, ref MapInitEvent args)
    {
        // to avoid copy pasting the name between each entity
        _meta.SetEntityName(ent.Owner, _language.GetLanguagePrototype(ent.Comp.LanguageId)!.Name);
    }

    [SubscribeLocalEvent]
    private void OnLanguageAdded(Entity<LanguageKnowledgeComponent> ent, ref KnowledgeAddedEvent args)
    {
        var speaker = EnsureComp<LanguageSpeakerComponent>(args.Holder);
        UpdateEntityLanguages((args.Holder, speaker));
    }

    [SubscribeLocalEvent]
    private void OnLanguageRemoved(Entity<LanguageKnowledgeComponent> ent, ref KnowledgeRemovedEvent args)
    {
        if (args.Container.Comp.ActiveLanguage == ent.Owner)
            ChangeLanguage(args.Container, null);

        if (TryComp<LanguageSpeakerComponent>(args.Holder, out var speaker))
            UpdateEntityLanguages((args.Holder, speaker));
    }

    // Arcane-Start: Recompute language lists after applying or removing a chassis's grants.
    private void RefreshBorgLanguages(EntityUid uid)
    {
        if (!TryComp<LanguageSpeakerComponent>(uid, out var speaker))
            return;

        if (GetContainer(uid) != null)
        {
            UpdateEntityLanguages((uid, speaker));
            return;
        }

        speaker.Speaks.Clear();
        speaker.Understands.Clear();
        if (Prototype(uid)?.TryGetComponent<LanguageSpeakerComponent>(out var defaults) == true)
        {
            speaker.Speaks.AddRange(defaults.Speaks);
            speaker.Understands.AddRange(defaults.Understands);
        }
        _language.EnsureValidLanguage((uid, speaker));
        Dirty(uid, speaker);
    }
    // Arcane-End

    /// <summary>
    /// Directly sets the current spoken language.
    /// </summary>
    public void ChangeLanguage(Entity<KnowledgeContainerComponent> ent, EntityUid? unit)
    {
        ent.Comp.ActiveLanguage = unit; // Arcane-Edit: always clear > track the selected native language
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.ActiveLanguage));
    }

    /// <summary>
    /// Get the corresponding knowledge entity prototype for a given language.
    /// </summary>
    public override EntProtoId LanguageUnit(ProtoId<LanguagePrototype> lang)
    {
        var id = $"Language{lang}";
        DebugTools.Assert(ProtoMan.HasIndex<EntityPrototype>(id), $"Language {lang} has no knowledge prototype!");
        return id;
    }

    public void UpdateEntityLanguages(Entity<LanguageSpeakerComponent> ent)
    {
        // Arcane-Edit-Start: A speaker without a knowledge container keeps its native lists.
        var ev = new DetermineEntityLanguagesEvent();
        if (GetKnowledgeWith<LanguageKnowledgeComponent>(ent.Owner) is { } known)
        // Arcane-Edit-End
        {
            foreach (var language in known)
            {
                if (language.Comp2.NetLevel >= LanguageKnowledgeComponent.SpeakLevel) // Arcane-Edit: boolean > proficiency level 2
                    ev.SpokenLanguages.Add(language.Comp1.LanguageId);
                if (language.Comp2.NetLevel >= LanguageKnowledgeComponent.UnderstandLevel) // Arcane-Edit: boolean > proficiency level 1
                    ev.UnderstoodLanguages.Add(language.Comp1.LanguageId);
            }
        }
        else
        {
            // Fallback for anything that doesn't have a knowledge container like an item.
            foreach (var spoken in ent.Comp.Speaks)
            {
                ev.SpokenLanguages.Add(spoken);
            }
            foreach (var understood in ent.Comp.Understands) // Arcane-Edit: spoken > understood
            {
                ev.UnderstoodLanguages.Add(understood);
            }
        }

        RaiseLocalEvent(ent, ref ev);

        ent.Comp.Speaks.Clear();
        ent.Comp.Understands.Clear();

        ent.Comp.Speaks.AddRange(ev.SpokenLanguages);
        ent.Comp.Understands.AddRange(ev.UnderstoodLanguages);
        Dirty(ent); // Arcane: The current language may still be valid while the available lists have changed.

        _language.EnsureValidLanguage(ent.AsNullable());

        SpeakerToKnowledge(ent);
    }

    private void SpeakerToKnowledge(Entity<LanguageSpeakerComponent> ent)
    {
        if (GetContainer(ent.Owner) is not { } brain ||
            GetKnowledgeWith<LanguageKnowledgeComponent>(brain) is not { } known)
            return;

        foreach (var language in known)
        {
            if (ent.Comp.CurrentLanguage == language.Comp1.LanguageId)
            {
                ChangeLanguage(brain, language);
                return;
            }
        }

        // If it gets here, this means that there is no language skill that the user is. (i.e. must use a translator.)
        ChangeLanguage(brain, null);
    }

    [SubscribeLocalEvent]
    private void OnLanguageAdd(Entity<LanguageSpeakerComponent> ent, ref AddLanguageEvent args)
    {
        if (GetContainer(ent.Owner) is not { } brain)
            return;

        args.Handled = true;

        // We add the intrinsically known languages first so other systems can manipulate them easily
        // Arcane-Edit-Start: Speaking always includes comprehension.
        var level = args.AddSpoken ? LanguageKnowledgeComponent.SpeakLevel
            : args.AddUnderstood ? LanguageKnowledgeComponent.UnderstandLevel : 0;
        if (level > 0)
            EnsureKnowledge(brain, LanguageUnit(args.Language), level);
        // Arcane-Edit-End

        UpdateEntityLanguages(ent);
    }

    [SubscribeLocalEvent]
    private void OnLanguageRemove(Entity<LanguageSpeakerComponent> ent, ref RemoveLanguageEvent args)
    {
        var id = LanguageUnit(args.Language);
        if (GetContainer(ent.Owner) is not { } brain ||
            GetKnowledge(brain, id) is not { } unit)
            return;

        args.Handled = true;

        // Arcane-Edit-Start: Removing comprehension also removes the ability to speak.
        if (args.RemoveUnderstood)
            unit.Comp.LearnedLevel = 0;
        else if (args.RemoveSpoken)
            unit.Comp.LearnedLevel = Math.Min(unit.Comp.LearnedLevel, LanguageKnowledgeComponent.UnderstandLevel);
        Dirty(unit);
        // Arcane-Edit-End

        UpdateEntityLanguages(ent);
    }

    [SubscribeLocalEvent]
    private void OnLanguageUpdate(Entity<LanguageSpeakerComponent> ent, ref UpdateLanguageEvent args)
    {
        UpdateEntityLanguages(ent);
    }

    // Arcane-Start
    private void OnSpeakerBodyInit(Entity<LanguageSpeakerComponent> ent, ref BodyInitEvent args)
    {
        InitSpeakerLanguages(ent);
        if (!_timing.ApplyingState && HasComp<HumanoidProfileComponent>(ent) && GetContainer(ent) is { } brain &&
            GetKnowledge(brain, LanguageUnit(CommonLanguageSystem.FallbackLanguagePrototype)) == null)
        {
            // Native Common does not depend on a language chip or occupy one of its slots.
            EnsureKnowledge(brain, LanguageUnit(CommonLanguageSystem.FallbackLanguagePrototype),
                LanguageKnowledgeComponent.SpeakLevel, popup: false);
        }
    }

    private void OnSpeakerMapInit(Entity<LanguageSpeakerComponent> ent, ref MapInitEvent args)
    {
        InitSpeakerLanguages(ent);
    }
    // Arcane-End

    private void InitSpeakerLanguages(Entity<LanguageSpeakerComponent> ent) // Arcane-Edit: OnSpeakerMapInit > InitSpeakerLanguages helper
    {
        // always start with spoken language regardless of knowledge
        _language.EnsureValidLanguage(ent.AsNullable());
        if (GetContainer(ent.Owner) is not { } brain)
        {
            // just use mob yml languages
            return;
        }

        var allLanguages = new List<(ProtoId<LanguagePrototype>, bool)>();
        foreach (var id in ent.Comp.Speaks)
        {
            allLanguages.Add((id, true));
        }
        // don't add duplicates when you both speak and understand a language
        foreach (var id in ent.Comp.Understands)
        {
            if (!ent.Comp.Speaks.Contains(id))
                allLanguages.Add((id, false));
        }

        foreach (var (lang, speaks) in allLanguages)
        {
            // Arcane-Edit-Start: Transfer the initial speaker capabilities to native knowledge.
            var level = speaks ? LanguageKnowledgeComponent.SpeakLevel : LanguageKnowledgeComponent.UnderstandLevel;
            if (EnsureKnowledge(brain, LanguageUnit(lang), level, popup: false) == null)
                Log.Error($"Failed to add language knowledge {lang} to {ToPrettyString(ent)}!");
            // Arcane-Edit-End
        }

        UpdateEntityLanguages(ent);
    }

    [SubscribeLocalEvent]
    private void OnLanguageHeard(Entity<KnowledgeHolderComponent> ent, ref ChatMessageOverrideInVoiceRangeEvent args)
    {
        if (args.Source == ent.Owner)
            return; // Same person, no need.

        if (GetContainer(ent.Owner) is not { } brain)
            return;
        var languageId = LanguageUnit(args.Language);

        // Try obfuscate speech if can't listen well.
        if (GetKnowledge(brain, languageId) is { } unit && unit.Comp.NetLevel >= LanguageKnowledgeComponent.UnderstandLevel) // Arcane-Edit: mastery 2 > proficiency 1
            return;

        // Use Obfuscate logic through language system.
        var languageProto = ProtoMan.Index(args.Language);
        args.Message = _language.ObfuscateSpeech(args.Message, languageProto, ent.Owner);
        if (args.Speech is { } speech)
            args.WrappedMessage = _chat.WrapPublicMessage(args.Source, args.Name, args.Message, speech, languageProto, args.Color);
    }
}

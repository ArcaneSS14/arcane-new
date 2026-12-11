// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Language;

namespace Content.Trauma.Shared.Language.Components;

/// <summary>
/// Assigned to the knowledge entity that holds information about what languages the parent knows.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class LanguageKnowledgeComponent : Component
{
    // Arcane-Edit-Start: Native proficiency is the networked Knowledge level, not two flags.
    public const int UnderstandLevel = 1;
    public const int SpeakLevel = 2;
    // Arcane-Edit-End

    /// <summary>
    ///     Id of the language this knowledge represents.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<LanguagePrototype> LanguageId;
}

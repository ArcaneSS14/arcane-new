using Content.Shared.StatusIcon;
using Content.Shared.Radio;
using Content.Trauma.Common.CollectiveMind;
using Content.Trauma.Common.Language;
using Robust.Shared.Prototypes;

namespace Content.Shared.Chat.TypingIndicator;

/// <summary>
/// Public presentation rules. Channel membership and equipment eligibility are checked
/// independently on the server; neither channel IDs nor membership are replicated as visuals.
/// </summary>
[Prototype]
public sealed partial class TypingIndicatorPolicyPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<TypingIndicatorPrototype> Emote;

    [DataField(required: true)]
    public ProtoId<TypingIndicatorPrototype> Radio;

    [DataField]
    public Dictionary<ChatSelectChannel, TypingIndicatorMode> Channels = new();

    [DataField]
    public Dictionary<ProtoId<RadioChannelPrototype>, TypingIndicatorMode> RadioChannels = new();

    [DataField]
    public Dictionary<ProtoId<CollectiveMindPrototype>, TypingIndicatorMode> CollectiveMinds = new();

    /// <summary>
    /// Languages with a separate non-local speech route. These never relay typing to other devices.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<LanguagePrototype>, TypingIndicatorMode> LanguageOverrides = new();

    [DataField]
    public Dictionary<ProtoId<JobIconPrototype>, ProtoId<TypingIndicatorPrototype>> JobIcons = new();
}

public enum TypingIndicatorMode : byte
{
    None,
    Ordinary,
    Emote,
    Radio
}

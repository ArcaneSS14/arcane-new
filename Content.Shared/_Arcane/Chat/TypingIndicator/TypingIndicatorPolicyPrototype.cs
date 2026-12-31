using Content.Shared.Radio;
using Content.Shared.StatusIcon;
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

    /// <summary>
    /// Visual for emotes from humanoids that do not use their own body indicator.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TypingIndicatorPrototype> Emote;

    /// <summary>
    /// Visual for permitted radio messages transmitted through an eligible worn headset.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TypingIndicatorPrototype> Radio;

    /// <summary>
    /// Presentation mode for each chat selection; missing entries and None hide the indicator.
    /// </summary>
    [DataField]
    public Dictionary<ChatSelectChannel, TypingIndicatorMode> Channels = new();

    /// <summary>
    /// Presentation mode for each resolved radio channel; missing entries use Ordinary.
    /// Radio requires an eligible transmitting headset, and None hides valid transmissions.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<RadioChannelPrototype>, TypingIndicatorMode> RadioChannels = new();

    /// <summary>
    /// Presentation for collective minds. Only an explicit Ordinary entry can show a neutral body
    /// indicator after membership is validated; other and missing entries remain hidden.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<CollectiveMindPrototype>, TypingIndicatorMode> CollectiveMinds = new();

    /// <summary>
    /// Languages with a separate non-local speech route. These never relay typing to other devices.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<LanguagePrototype>, TypingIndicatorMode> LanguageOverrides = new();

    /// <summary>
    /// Department visual for the job icon on the status HUD's resolved ID card.
    /// Unmapped icons or cards with department display disabled retain the ordinary visual.
    /// </summary>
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

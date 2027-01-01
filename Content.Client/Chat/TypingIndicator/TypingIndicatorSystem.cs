using Content.Shared.CCVar;
using Content.Shared.Chat.TypingIndicator;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

// Arcane-Start
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;
// Arcane-End

namespace Content.Client.Chat.TypingIndicator;

// Client-side typing system tracks user input in chat box
public sealed partial class TypingIndicatorSystem : SharedTypingIndicatorSystem
{
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly TimeSpan _typingTimeout = TimeSpan.FromSeconds(2);
    // Arcane-Edit-Start: The directional window and main chat are independent inputs.
    private TimeSpan _lastChatTextChange;
    private TimeSpan _lastEmoteTextChange;
    private bool _isClientChatTyping;
    private bool _isClientEmoteTyping;
    private ChatBox? _focusedChat;
    private ChatSelectChannel _channel;
    private char _prefix;
    private char _prefixKey;
    private (EntityUid Entity, TypingIndicatorState State, ChatSelectChannel Channel, char Prefix, char PrefixKey)? _lastSent;
    // Arcane-Edit-End
    private bool _isClientEmoteWindowActive; // Arcane

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, CCVars.ChatShowTypingIndicator, OnShowTypingChanged);
        // Arcane-Start
        _playerManager.LocalPlayerAttached += OnLocalPlayerAttached;
        _playerManager.LocalPlayerDetached += OnLocalPlayerDetached;
        // Arcane-End
    }

    // Arcane-Start
    public override void Shutdown()
    {
        _playerManager.LocalPlayerAttached -= OnLocalPlayerAttached;
        _playerManager.LocalPlayerDetached -= OnLocalPlayerDetached;
        base.Shutdown();
    }

    private void OnLocalPlayerAttached(EntityUid uid)
    {
        _lastSent = null;
        _isClientChatTyping = false;
        _isClientEmoteTyping = false;
        ClientUpdateTyping();
    }

    private void OnLocalPlayerDetached(EntityUid uid)
    {
        _lastSent = null;
        _isClientChatTyping = false;
        _isClientEmoteTyping = false;
    }
    // Arcane-End

    // Arcane-Start
    /// <summary>
    /// Tracks the directional-emote window independently of the main chat input.
    /// </summary>
    public void ClientChangedWindowStatus(bool isOpen)
    {
        _isClientEmoteWindowActive = isOpen;
        _isClientEmoteTyping = false;
        ClientUpdateTyping();
    }
    // Arcane-End

    // Arcane-Edit-Start: Focus and selection are tracked independently of the opt-out.
    /// <summary>
    /// Marks text activity in the open directional-emote window without changing the main chat's state.
    /// </summary>
    public void ClientChangedChatText()
    {
        if (!_isClientEmoteWindowActive)
            return;

        _isClientEmoteTyping = true;
        _lastEmoteTextChange = _time.CurTime;
        ClientUpdateTyping();
    }

    /// <summary>
    /// Updates text activity and the resolved channel for the currently focused main chat input.
    /// </summary>
    public void ClientChangedChatText(ChatBox box, ChatSelectChannel channel, char prefix, char prefixKey)
    {
        if (_focusedChat != box)
            return;

        _channel = channel;
        _prefix = prefix;
        _prefixKey = prefixKey;
        _isClientChatTyping = true;
        _lastChatTextChange = _time.CurTime;
        ClientUpdateTyping();
    }

    /// <summary>
    /// Clears directional-emote typing and window state after its own submission.
    /// </summary>
    public void ClientSubmittedChatText()
    {
        // The directional window closes after its own submission.
        _isClientEmoteTyping = false;
        _isClientEmoteWindowActive = false;
        ClientUpdateTyping();
    }

    /// <summary>
    /// Clears typing ownership for the focused main chat before its programmatic text clear.
    /// </summary>
    public void ClientSubmittedChatText(ChatBox box)
    {
        // The main chat clears and releases only this input immediately afterwards.
        // Ignore the intermediate programmatic text-changed notification.
        if (_focusedChat != box)
            return;

        _focusedChat = null;
        _isClientChatTyping = false;
        ClientUpdateTyping();
    }

    /// <summary>
    /// Tracks the main chat input that owns typing state and clears stale activity on focus changes.
    /// </summary>
    public void ClientChangedChatFocus(ChatBox box, bool isFocused, ChatSelectChannel channel, char prefix, char prefixKey)
    {
        if (isFocused)
        {
            _focusedChat = box;
            _channel = channel;
            _prefix = prefix;
            _prefixKey = prefixKey;
            _isClientChatTyping = false;
        }
        else if (_focusedChat == box)
        {
            _focusedChat = null;
            _isClientChatTyping = false;
        }

        ClientUpdateTyping();
    }

    /// <summary>
    /// Updates the focused chat's presentation route without counting the change as text activity.
    /// </summary>
    public void ClientChangedChatChannel(ChatBox box, ChatSelectChannel channel, char prefix, char prefixKey)
    {
        if (_focusedChat != box)
            return;

        _channel = channel;
        _prefix = prefix;
        _prefixKey = prefixKey;
        ClientUpdateTyping();
    }
    // Arcane-Edit-End

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_time.IsFirstTimePredicted)
            return;

        // Arcane-Edit-Start: Expire each input's typing state independently.
        var changed = false;
        if (_isClientChatTyping && _time.CurTime - _lastChatTextChange > _typingTimeout)
        {
            _isClientChatTyping = false;
            changed = true;
        }

        if (_isClientEmoteTyping && _time.CurTime - _lastEmoteTextChange > _typingTimeout)
        {
            _isClientEmoteTyping = false;
            changed = true;
        }

        if (changed)
            ClientUpdateTyping();
        // Arcane-Edit-End
    }

    // Arcane-Edit-Start: Only send state changes, and send None on opt-out.
    private void ClientUpdateTyping()
    {
        if (_playerManager.LocalEntity is not { } entity)
            return;

        var state = TypingIndicatorState.None;
        var channel = _focusedChat != null ? _channel : ChatSelectChannel.Emotes;
        var prefix = _focusedChat != null ? _prefix : '\0';
        var prefixKey = _focusedChat != null ? _prefixKey : '\0';
        if (_cfg.GetCVar(CCVars.ChatShowTypingIndicator) && (_focusedChat != null || _isClientEmoteWindowActive))
        {
            var typing = _focusedChat != null ? _isClientChatTyping : _isClientEmoteTyping;
            state = typing ? TypingIndicatorState.Typing : TypingIndicatorState.Idle;
        }
        else
        {
            channel = ChatSelectChannel.None;
            prefix = '\0';
            prefixKey = '\0';
        }

        var update = (entity, state, channel, prefix, prefixKey);
        if (_lastSent == update)
            return;

        _lastSent = update;
        RaiseNetworkEvent(new TypingChangedEvent(GetNetEntity(entity), state, channel, prefix, prefixKey));
    }

    private void OnShowTypingChanged(bool showTyping)
    {
        _isClientChatTyping = false;
        _isClientEmoteTyping = false;
        ClientUpdateTyping();
    }
    // Arcane-Edit-End
}

using System.Globalization;
using System.Linq;
using Content.Client.Localizations;
using Content.Arcane.Shared.PdaMessenger;
using Content.Arcane.Shared.NanoGallery;
using Content.Arcane.Client.NanoGallery;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.PdaMessenger;

public sealed partial class PdaMessengerUiFragment
{
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly Dictionary<string, string> _drafts = new();
    private readonly Dictionary<(string, int, string), PdaMessengerPortraitControl> _portraits = new();
    private readonly Dictionary<Guid, PdaMediaImage> _media = new();
    private readonly Dictionary<Guid, (float At, int Count)> _requests = new();
    private readonly List<(Guid Id, PdaMediaThumbnail Image)> _images = new();
    private readonly HashSet<string> _members = new();
    private float _clock, _nextRequest;
    private Popup? _popup;
    private Action? _rebuildAux;
    private Guid? _attachment;
    private int _replyFocusVersion;
    private int? _reply, _edit;
    private string? _preEditText, _groupTitle, _lastServerConversation, _requestedConversation;
    internal event Action<IPdaMessengerUiMessagePayload>? OnAction;
    internal event Action<Guid>? OnMediaRequest;
    private PdaMessengerConversationSummary? Summary => _state?.Conversations.FirstOrDefault(c => c.Peer.UserId == _recipientId) is { ConversationId: not null } s ? s : null;
    private static string T(string key) => Loc.GetString("pda-messenger-ui-" + key);

    private void WireActions()
    {
        GroupButton.OnPressed += _ => ShowGroup();
        PresenceButton.OnPressed += _ => ShowPresence();
        FindButton.OnPressed += _ =>
        {
            ChatSearchInput.Visible = !ChatSearchInput.Visible;
            if (ChatSearchInput.Visible)
                ChatSearchInput.GrabKeyboardFocus();
            else
                ChatSearchInput.Clear();
        };
        ChatSearchInput.OnTextChanged += _ => Redraw();
        WireToolbarIcons();
        ChatMenuButton.OnPressed += _ => ShowChatMenu();
        AttachButton.AddChild(_attachmentGlyph);
        AttachButton.OnPressed += _ => ShowPicker();
        ComposerContext.OnPressed += _ => ResetComposition();
    }

    private void CultureChanged(CultureInfo previous, CultureInfo current)
    {
        ClosePopup();
        _cultureRevision++;
        SearchInput.PlaceHolder = T("search");
        MessageInput.PlaceHolder = T("input");
        SendButton.Text = T("send");
        EmptyChatLabel.Text = T("select-chat");
        GroupButton.ToolTip = T("new-group");
        FindButton.ToolTip = ChatSearchInput.PlaceHolder = T("find-chat");
        ChatMenuButton.ToolTip = T("chat-menu");
        AttachButton.ToolTip = T("attach");
        BackToContactsButton.ToolTip = T("back");
        _rebuildAux?.Invoke();
        UpdateComposerContext();
        _drawnHistory = default;
        if (_state is { } state)
            UpdateState(state);
    }

    private void ResetAccountPresentation()
    {
        ClosePopup();
        CloseAux();
        _drafts.Clear();
        ClearRetainedRows();
        _portraits.Clear();
        _media.Clear();
        _requests.Clear();
        _images.Clear();
        _groupIconFallbacks.Clear();
        _members.Clear();
        _groupTitle = null;
        _requestedConversation = _lastServerConversation = null;
        ResetComposition(restore: false);
    }

    private void RememberDraft()
    {
        if (GetConversationId() is not { } id)
            return;
        if (MessageInput.Text.Length == 0)
            _drafts.Remove(id);
        else
            _drafts[id] = MessageInput.Text;
    }

    private void RestoreDraft() => MessageInput.Text = GetConversationId() is { } id ? _drafts.GetValueOrDefault(id, "") : "";
    private void RequestConversation(string? id)
    {
        _requestedConversation = id;
        OnOpenConversation?.Invoke(id);
    }

    private void SyncConversation(PdaMessengerUiState state)
    {
        var server = state.ActiveConversationId;
        if (_replyFocusVersion != state.ReplyFocusVersion)
        {
            _replyFocusVersion = state.ReplyFocusVersion;
            if (server != null)
            {
                ClosePopup();
                CloseAux();
                ChatSearchInput.Visible = false;
                ChatSearchInput.Clear();
                _showCompactChat = true;
                _lastServerConversation = null;
                _requestedConversation = null;
            }
        }

        if (_requestedConversation != null && server != _requestedConversation && server == _lastServerConversation)
            return;
        if (server != null && server != GetConversationId() && (_recipientId == null || server != _lastServerConversation))
        {
            foreach (var thread in state.Conversations)
            {
                if (thread.ConversationId != server)
                    continue;
                ClosePopup();
                CloseAux();
                ResetComposition();
                RememberDraft();
                ChatSearchInput.Visible = false;
                ChatSearchInput.Clear();
                _recipientId = thread.Peer.UserId;
                _selectedFallbackPeer = thread.Peer;
                RestoreDraft();
                _showCompactChat = true;
                break;
            }
        }
        else if (server != null && server != _lastServerConversation)
            _showCompactChat = true;
        _lastServerConversation = server;
        _requestedConversation = null;
    }

    private static string PresenceText(PdaMessengerPresence value) => T(value switch
    {
        PdaMessengerPresence.Inactive => "presence-inactive",
        PdaMessengerPresence.DoNotDisturb => "presence-dnd",
        _ => "presence-active",
    });

    private StyleBoxFlat PresenceDot(PdaMessengerPresence value) => value switch
    {
        PdaMessengerPresence.Inactive => _warnDotBox,
        PdaMessengerPresence.DoNotDisturb => _dangerDotBox,
        _ => _onlineDotBox,
    };

    private PdaMessengerPortraitControl Portrait(PdaMessengerContact contact, int size, string slot)
    {
        var key = (contact.UserId, size, slot);
        if (!_portraits.TryGetValue(key, out var control))
        {
            if (_portraits.Count >= 256)
                foreach (var old in _portraits.Where(pair => !pair.Value.IsInsideTree).Select(pair => pair.Key).ToArray())
                    _portraits.Remove(old);
            control = new PdaMessengerPortraitControl(size);
            if (_portraits.Count < 256)
                _portraits[key] = control;
        }
        control.Orphan();
        control.SetPortrait(contact.Portrait, contact.Name);
        return control;
    }

    private Button ActionButton(string key, Action action, bool clipText = true)
    {
        var button = new Button { Text = T(key), StyleBoxOverride = _sendButtonBox, ClipText = clipText };
        button.Label.FontColorOverride = _palette.Fg;
        button.OnPressed += _ => action();
        return button;
    }

    private void BeginAux(string title, Action rebuild)
    {
        ClosePopup();
        _rebuildAux = rebuild;
        MainPane.Visible = false;
        AuxiliaryPane.Visible = true;
        AuxiliaryPane.RemoveAllChildren();
        var header = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        header.AddChild(ActionButton("back", CloseAux, clipText: false));
        header.AddChild(new Label { Text = title, HorizontalExpand = true, ClipText = true });
        AuxiliaryPane.AddChild(header);
    }

    private void CloseAux()
    {
        _rebuildAux = null;
        AuxiliaryPane.Visible = false;
        AuxiliaryPane.RemoveAllChildren();
        MainPane.Visible = true;
    }

    private BoxContainer ListArea()
    {
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3, HorizontalExpand = true };
        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        scroll.AddChild(body);
        AuxiliaryPane.AddChild(scroll);
        return body;
    }

    private void ShowGroup()
    {
        BeginAux(T("new-group"), ShowGroup);
        if (_state is not { } state)
            return;
        _members.IntersectWith(state.Contacts.Select(c => c.UserId));
        var title = new LineEdit { Text = _groupTitle ?? "", PlaceHolder = T("group-title"), IsValid = t => t.Length <= PdaMessengerConversation.MaxTitleLength };
        AuxiliaryPane.AddChild(title);
        var list = ListArea();
        var create = ActionButton("create-group", () =>
        {
            OnAction?.Invoke(new PdaMessengerCreateGroup(title.Text.Trim(), _members.ToList()));
            _groupTitle = null;
            _members.Clear();
            _requestedConversation = null;
            CloseAux();
        });
        void Refresh()
        {
            _groupTitle = title.Text;
            create.Disabled = string.IsNullOrWhiteSpace(title.Text) || title.Text.Length > PdaMessengerConversation.MaxTitleLength
                || _members.Count == 0 || _members.Count >= PdaMessengerConversation.MaxGroupSize;
        }
        foreach (var contact in state.Contacts)
        {
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 5 };
            row.AddChild(Portrait(contact, 28, "group-form"));
            var job = contact.FormatJobTitle();
            var select = new Button { Text = string.IsNullOrWhiteSpace(job) ? contact.Name : $"{contact.Name} ({job})", ClipText = true, HorizontalExpand = true, ToggleMode = true, Pressed = _members.Contains(contact.UserId) };
            select.OnPressed += _ =>
            {
                if (!_members.Remove(contact.UserId) && _members.Count < PdaMessengerConversation.MaxGroupSize - 1)
                    _members.Add(contact.UserId);
                select.Pressed = _members.Contains(contact.UserId);
                Refresh();
            };
            row.AddChild(select);
            list.AddChild(row);
        }
        title.OnTextChanged += _ => Refresh();
        Refresh();
        AuxiliaryPane.AddChild(create);
    }

    private void Command(PdaMessengerAction action, int message = -1, string text = "", byte reaction = 0)
    {
        if (GetConversationId() is { } id)
            OnAction?.Invoke(new PdaMessengerCommand(action, id, message, text, reaction));
    }

    private bool Muted => _state?.MutedConversationIds.Contains(GetConversationId() ?? "") == true;
    private void ToggleMute()
    {
        Command(Muted ? PdaMessengerAction.Unmute : PdaMessengerAction.Mute);
        CloseAux();
    }

    private BoxContainer CreatePopup(float minimumWidth = 230)
    {
        ClosePopup();
        var popup = new Popup();
        var panel = new PanelContainer { MinWidth = minimumWidth, PanelOverride = _rowNormalBox };
        var list = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        panel.AddChild(list);
        popup.AddChild(panel);
        _popup = popup;
        popup.OnPopupHide += () => { if (_popup == popup) _popup = null; };
        return list;
    }

    private void ClosePopup()
    {
        var old = _popup;
        _popup = null;
        old?.Close();
    }

    private void ShowChatMenu()
    {
        var list = CreatePopup();
        list.AddChild(ActionButton(Muted ? "unmute" : "mute", () => { ClosePopup(); ToggleMute(); }));
        list.AddChild(ActionButton(Summary?.IsGroup == true ? "group-info" : "profile", ShowProfile));
        _popup?.OpenAtMouse();
    }

    private void ShowProfile()
    {
        var group = Summary?.IsGroup == true;
        BeginAux(T(group ? "group-info" : "profile"), ShowProfile);
        if (group)
        {
            AddGroupIconActions();
            var list = ListArea();
            if (_state is { } state)
                foreach (var contact in state.ActiveParticipants)
                {
                    var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 5 };
                    row.AddChild(Portrait(contact, 28, "group-info"));
                    row.AddChild(new Label { Text = contact.Name, ClipText = true, HorizontalExpand = true });
                    row.AddChild(new Label { Text = PresenceText(contact.Presence) });
                    list.AddChild(row);
                }
            AuxiliaryPane.AddChild(ActionButton("leave-group", () => { Command(PdaMessengerAction.Leave); RememberDraft(); _recipientId = null; CloseAux(); UpdatePaneVisibility(); }));
            return;
        }
        if ((_state?.Contacts.FirstOrDefault(c => c.UserId == _recipientId) is { UserId: not null } online ? online : _selectedFallbackPeer) is not { } peer)
            return;
        var portrait = Portrait(peer, 72, "profile");
        portrait.HorizontalAlignment = HAlignment.Center;
        AuxiliaryPane.AddChild(portrait);
        foreach (var value in new[] { peer.Name, peer.FormatJobTitle(), PresenceText(peer.Presence) })
            AuxiliaryPane.AddChild(new Label { Text = value, Align = Label.AlignMode.Center, ClipText = true });
        var rowButtons = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 5, HorizontalAlignment = HAlignment.Center };
        rowButtons.AddChild(ActionButton("profile-message", CloseAux, clipText: false));
        rowButtons.AddChild(ActionButton("profile-mute", ToggleMute, clipText: false));
        rowButtons.AddChild(ActionButton("profile-more", () => ShowProfileMore(peer), clipText: false));
        AuxiliaryPane.AddChild(rowButtons);
    }

    private void ShowProfileMore(PdaMessengerContact peer)
    {
        BeginAux(T("profile-more"), () => ShowProfileMore(peer));
        var blocked = _state?.BlockedUserIds.Contains(peer.UserId) == true;
        AuxiliaryPane.AddChild(ActionButton(blocked ? "unblock" : "block", () => { OnAction?.Invoke(new PdaMessengerSetBlocked(peer.UserId, !blocked)); CloseAux(); }));
    }

    private void ShowMessageMenu(PdaMessengerMessage message, bool own)
    {
        var list = CreatePopup();
        var reactions = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 2 };
        for (byte i = 0; i < PdaMessengerConversation.ReactionCount; i++)
        {
            var reaction = i;
            reactions.AddChild(ActionButton("reaction-" + i,
                () => { ClosePopup(); Command(PdaMessengerAction.React, message.Id, reaction: reaction); }, clipText: false));
        }
        list.AddChild(reactions);
        void Add(string label, Action action) => list.AddChild(ActionButton(label, () => { ClosePopup(); action(); }));
        Add("reply", () => { ResetComposition(); _reply = message.Id; UpdateComposerContext(); MessageInput.GrabKeyboardFocus(); });
        var pinned = _state?.PinnedMessageId == message.Id;
        Add(pinned ? "unpin" : "pin", () => Command(pinned ? PdaMessengerAction.Unpin : PdaMessengerAction.Pin, message.Id));
        if (message.Text.Length != 0)
            Add("copy-text", () => IoCManager.Resolve<IClipboardManager>().SetText(message.Text));
        Add("forward", () => ShowForward(message.Id));
        if (message.ImageId != null)
            Add("save-image", () => Command(PdaMessengerAction.SaveImage, message.Id));
        if (own)
        {
            Add("edit", () =>
            {
                ResetComposition();
                _preEditText = MessageInput.Text;
                _edit = message.Id;
                MessageInput.Text = message.Text;
                UpdateComposerContext();
                MessageInput.GrabKeyboardFocus();
            });
            Add("delete", () => Command(PdaMessengerAction.Delete, message.Id));
        }
        _popup?.OpenAtMouse();
    }

    private void ShowForward(int message)
    {
        BeginAux(T("forward"), () => ShowForward(message));
        var list = ListArea();
        if (_state is not { } state)
            return;
        var shown = new HashSet<string>();
        foreach (var peer in state.Conversations.Select(c => c.Peer).Concat(state.Contacts))
        {
            if (!shown.Add(peer.UserId))
                continue;
            var button = new Button { Text = peer.Name, ClipText = true };
            button.OnPressed += _ => { Command(PdaMessengerAction.Forward, message, peer.UserId); CloseAux(); };
            list.AddChild(button);
        }
    }

    private void ShowPicker()
    {
        BeginAux(T("attach"), ShowPicker);
        var list = ListArea();
        if (_state?.Gallery is not { Count: > 0 } entries)
        {
            list.AddChild(new Label { Text = T("gallery-empty") });
            return;
        }
        foreach (var entry in entries)
        {
            var button = new ContainerButton { StyleBoxOverride = _rowNormalBox, HorizontalExpand = true };
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 5 };
            row.AddChild(Thumbnail(entry.ImageId, 42, 52));
            row.AddChild(new Label { Text = entry.Title, ClipText = true, HorizontalExpand = true });
            button.AddChild(row);
            button.OnPressed += _ => { _attachment = entry.ImageId; CloseAux(); UpdateComposerContext(); };
            list.AddChild(button);
        }
    }

    private void ShowImage(Guid id, PdaMediaZoomViewport? viewer = null)
    {
        if (viewer == null)
        {
            viewer = new PdaMediaZoomViewport(260);
            TrackThumbnail(id, viewer.Image);
        }

        viewer.RefreshLocalization();
        BeginAux(T("image-preview"), () => ShowImage(id, viewer));
        AuxiliaryPane.AddChild(viewer);
    }

    private PdaMediaThumbnail Thumbnail(Guid id, int height, int width = 340)
    {
        var image = new PdaMediaThumbnail { SetHeight = height, MinWidth = Math.Min(112, width), MaxWidth = width, HorizontalExpand = true };
        TrackThumbnail(id, image);
        return image;
    }

    private void TrackThumbnail(Guid id, PdaMediaThumbnail image)
    {
        if (_media.TryGetValue(id, out var cached))
            image.SetImage(cached);
        _images.Add((id, image));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _clock += args.DeltaSeconds;
        if (_clock < _nextRequest || !VisibleInTree)
            return;
        _images.RemoveAll(x => x.Image.Disposed || !x.Image.IsInsideTree);
        _groupIconFallbacks.RemoveAll(icon => icon.Fallback.Disposed || !icon.Fallback.IsInsideTree);
        foreach (var (id, image) in _images)
        {
            var retry = _requests.GetValueOrDefault(id);
            if (!image.VisibleInTree || _media.ContainsKey(id) || retry.At > _clock || retry.Count >= 3)
                continue;
            if (_requests.Count >= 128 && !_requests.ContainsKey(id))
                _requests.Remove(_requests.Keys.First());
            _requests[id] = (_clock + 3, retry.Count + 1);
            _nextRequest = _clock + 0.18f;
            OnMediaRequest?.Invoke(id);
            break;
        }
    }

    internal void UpdateMedia(PdaMediaImageMessage message)
    {
        if (!_requests.Remove(message.ImageId) || !message.Image.IsValid())
            return;
        if (_media.Count >= 128 && !_media.ContainsKey(message.ImageId))
            _media.Remove(_media.Keys.First());
        _media[message.ImageId] = message.Image;
        foreach (var (id, image) in _images)
            if (id == message.ImageId && image.IsInsideTree && !image.Disposed)
                image.SetImage(message.Image);
        foreach (var (id, fallback) in _groupIconFallbacks)
            if (id == message.ImageId && fallback.IsInsideTree && !fallback.Disposed)
                fallback.Visible = false;
    }

    private void Redraw()
    {
        _drawnHistory = default;
        UpdateChatPane();
    }

    private void UpdateComposerContext()
    {
        ComposerContext.Visible = _reply != null || _attachment != null || _edit != null;
        var context = _edit != null ? T("editing") : _reply != null ? T("replying") : T("image-attached");
        if (_attachment is { } id && _state?.Gallery.FirstOrDefault(entry => entry.ImageId == id) is { } attached)
            context = _reply != null ? $"{context} · {attached.Title}" : attached.Title;
        ComposerContext.Text = context + " ×";
        ComposerContext.ToolTip = T("cancel-compose");
        UpdateComposerState();
    }

    private void ResetComposition(bool restore = true)
    {
        _reply = null;
        _attachment = null;
        _edit = null;
        if (restore && _preEditText is { } old)
            MessageInput.Text = old;
        _preEditText = null;
        UpdateComposerContext();
    }

    // The bundled Exo2 and Noto fallback fonts lack the vertical ellipsis.
    private readonly MenuGlyph _menuGlyph = new()
    {
        MinSize = new Vector2(16),
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private sealed class MenuGlyph : Control
    {
        public Color Ink { get; set; } = Color.White;

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var center = (Vector2) PixelSize / 2f;
            for (var i = -1; i <= 1; i++)
                handle.DrawCircle(center + new Vector2(0, i * 5 * UIScale), 1.5f * UIScale, Ink);
        }
    }

    private readonly AttachmentGlyph _attachmentGlyph = new()
    {
        MinSize = new Vector2(16),
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private sealed class AttachmentGlyph : Control
    {
        private static readonly Vector2[] Points =
        {
            new(11, 5), new(7, 9), new(7, 11), new(9, 11), new(13, 7), new(13, 4),
            new(12, 3), new(10, 3), new(4, 9), new(4, 12), new(6, 14), new(9, 14), new(14, 9),
        };

        public Color Ink { get; set; } = Color.White;

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var offset = ((Vector2) PixelSize - new Vector2(16 * UIScale)) / 2f;
            for (var i = 1; i < Points.Length; i++)
                handle.DrawLine(offset + Points[i - 1] * UIScale, offset + Points[i] * UIScale, Ink);
        }
    }
}

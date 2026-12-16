using Content.Arcane.Shared.PdaMessenger;

namespace Content.Arcane.Client.PdaMessenger;

public sealed partial class PdaMessengerUiFragment
{
    private static readonly (PdaMessengerGroupIcon Id, string State, string Label)[] GroupBadges =
    [
        (PdaMessengerGroupIcon.Cargo, "cargo", "cargo"),
        (PdaMessengerGroupIcon.Engineering, "eng", "engineering"),
        (PdaMessengerGroupIcon.Medical, "medbay", "medical"),
        (PdaMessengerGroupIcon.Science, "sci", "science"),
        (PdaMessengerGroupIcon.Security, "security", "security"),
        (PdaMessengerGroupIcon.Hydroponics, "hydro", "hydroponics"),
        (PdaMessengerGroupIcon.Kitchen, "kitchen", "kitchen"),
        (PdaMessengerGroupIcon.Telecoms, "telecoms", "telecoms"),
    ];

    private static readonly ResPath GroupBadgeSprite = new("/Textures/Structures/Wallmounts/signs.rsi");
    private readonly Dictionary<PdaMessengerGroupIcon, Texture> _groupBadgeTextures = new();
    private Control? _headerGroupIcon;
    private (string Conversation, string Name, PdaMessengerGroupIcon? Icon) _headerGroupIconKey;

    private void ShowGroupHeaderIcon(PdaMessengerConversationSummary summary)
    {
        var key = (summary.ConversationId, summary.Peer.Name, summary.GroupIcon);
        if (_headerGroupIcon?.Parent == ChatPortrait && _headerGroupIconKey == key)
            return;

        ChatPortrait.RemoveAllChildren();
        _headerPortrait = null;
        _headerPortraitOwner = null;
        _headerGroupIcon = GroupIcon(summary.Peer.Name, summary.GroupIcon, 28);
        _headerGroupIconKey = key;
        ChatPortrait.AddChild(_headerGroupIcon);
    }

    private Control GroupIcon(string name, PdaMessengerGroupIcon? icon, int size)
    {
        foreach (var badge in GroupBadges)
        {
            if (badge.Id != icon)
                continue;

            if (!_groupBadgeTextures.TryGetValue(badge.Id, out var texture))
            {
                var sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
                texture = sprites.Frame0(new SpriteSpecifier.Rsi(GroupBadgeSprite, badge.State));
                _groupBadgeTextures.Add(badge.Id, texture);
            }

            return new TextureRect
            {
                Texture = texture,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                SetSize = new Vector2(size),
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            };
        }

        // Initials are local presentation only; a group has no character presence or portrait.
        var initials = new PdaMessengerPortraitControl(size);
        initials.SetPortrait(null, name);
        return initials;
    }

    private void AddGroupIconActions(PdaMessengerConversationSummary group)
    {
        if (!group.CanEditGroupIcon)
            return;

        AuxiliaryPane.AddChild(ActionButton("choose-group-icon", () => ShowGroupIconPicker(group.ConversationId)));
        if (group.GroupIcon != null)
            AuxiliaryPane.AddChild(ActionButton("remove-group-icon", () => ChooseGroupIcon(group.ConversationId, null)));
    }

    private void ShowGroupIconPicker(string conversationId)
    {
        if (Summary is not { IsGroup: true, CanEditGroupIcon: true } group || group.ConversationId != conversationId)
        {
            CloseAux();
            return;
        }

        BeginAux(T("choose-group-icon"), () => ShowGroupIconPicker(conversationId), () => ShowGroupInfo(conversationId));
        var grid = new GridContainer { Columns = 2, HSeparationOverride = 5, VSeparationOverride = 5, HorizontalExpand = true };
        ListArea().AddChild(grid);
        foreach (var badge in GroupBadges)
        {
            var label = T("group-icon-" + badge.Label);
            var button = new ContainerButton
            {
                StyleBoxOverride = group.GroupIcon == badge.Id ? _rowSelectedBox : _rowNormalBox,
                HorizontalExpand = true,
                ToolTip = label,
            };
            var row = new BoxContainer { SeparationOverride = 5, HorizontalExpand = true, MinHeight = 38 };
            row.AddChild(GroupIcon(group.Peer.Name, badge.Id, 32));
            row.AddChild(new Label { Text = label, ClipText = true, HorizontalExpand = true, FontColorOverride = _palette.Fg });
            button.AddChild(row);
            button.OnPressed += _ => ChooseGroupIcon(conversationId, badge.Id);
            grid.AddChild(button);
        }
    }

    private void ChooseGroupIcon(string conversationId, PdaMessengerGroupIcon? icon)
    {
        if (Summary is not { IsGroup: true, CanEditGroupIcon: true } group || group.ConversationId != conversationId)
            return;

        OnAction?.Invoke(new PdaMessengerSetGroupIcon(conversationId, icon));
        CloseAux();
    }
}

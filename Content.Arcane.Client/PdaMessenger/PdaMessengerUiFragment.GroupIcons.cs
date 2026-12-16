using Content.Arcane.Client.NanoGallery;
using Content.Arcane.Shared.PdaMessenger;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.PdaMessenger;

public sealed partial class PdaMessengerUiFragment
{
    private readonly List<(Guid Id, Control Fallback)> _groupIconFallbacks = new();
    private Control? _headerGroupIcon;
    private (string Conversation, string Name, Guid? Icon) _headerGroupIconKey;

    private void ShowGroupHeaderIcon(PdaMessengerConversationSummary summary)
    {
        var key = (summary.ConversationId, summary.Peer.Name, summary.GroupIconId);
        if (_headerGroupIcon?.Parent == ChatPortrait && _headerGroupIconKey == key)
            return;

        ChatPortrait.RemoveAllChildren();
        _headerPortrait = null;
        _headerPortraitOwner = null;
        _headerGroupIcon = GroupIcon(summary.Peer.Name, summary.GroupIconId, 28);
        _headerGroupIconKey = key;
        ChatPortrait.AddChild(_headerGroupIcon);
    }

    private Control GroupIcon(string name, Guid? imageId, int size)
    {
        var fallback = new PdaMessengerPortraitControl(size);
        fallback.SetPortrait(null, name);
        if (imageId is not { } id)
            return fallback;

        var icon = new PanelContainer { SetWidth = size, SetHeight = size, RectClipContent = true, MouseFilter = MouseFilterMode.Ignore };
        var image = new PdaMediaThumbnail { SetWidth = size, SetHeight = size, Stretch = TextureRect.StretchMode.KeepAspectCovered, MouseFilter = MouseFilterMode.Ignore };
        if (_media.TryGetValue(id, out var cached))
        {
            image.SetImage(cached);
            fallback.Visible = false;
        }
        _images.Add((id, image));
        _groupIconFallbacks.Add((id, fallback));
        icon.AddChild(fallback);
        icon.AddChild(image);
        return icon;
    }

    private void AddGroupIconActions()
    {
        if (Summary is not { IsGroup: true, CanEditGroupIcon: true } group)
            return;

        AuxiliaryPane.AddChild(ActionButton("choose-group-icon", () => ShowGroupIconPicker(group.ConversationId)));
        if (group.GroupIconId != null)
            AuxiliaryPane.AddChild(ActionButton("remove-group-icon", () => ChooseGroupIcon(group.ConversationId, null)));
    }

    private void ShowGroupIconPicker(string conversationId)
    {
        BeginAux(T("choose-group-icon"), () => ShowGroupIconPicker(conversationId));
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
            button.OnPressed += _ => ChooseGroupIcon(conversationId, entry.ImageId);
            list.AddChild(button);
        }
    }

    private void ChooseGroupIcon(string conversationId, Guid? imageId)
    {
        if (Summary is not { IsGroup: true, CanEditGroupIcon: true } group || group.ConversationId != conversationId)
            return;

        OnAction?.Invoke(new PdaMessengerSetGroupIcon(conversationId, imageId));
        CloseAux();
    }
}

using Content.Arcane.Shared.PdaMessenger;

namespace Content.Arcane.Client.PdaMessenger;

public sealed partial class PdaMessengerUiFragment
{
    private string? _waitingForGroupInfo;

    private void ShowGroupInfo(string groupId)
    {
        if (Summary is not { IsGroup: true } group || group.ConversationId != groupId || _state is not { } state)
        {
            CloseAux();
            return;
        }

        BeginAux(T("group-info"), () => ShowGroupInfo(groupId));
        AddGroupIconActions(group);
        var list = ListArea();
        if (state.ActiveConversationId != groupId)
            _waitingForGroupInfo = groupId;
        else
        {
            foreach (var contact in state.ActiveParticipants)
            {
                var button = new ContainerButton
                {
                    HorizontalExpand = true,
                    StyleBoxOverride = _rowNormalBox,
                    ToolTip = contact.Name,
                };
                var row = new BoxContainer { SeparationOverride = 5, HorizontalExpand = true };
                row.AddChild(Portrait(contact, 28, "group-info"));
                row.AddChild(new Label { Text = contact.Name, ClipText = true, HorizontalExpand = true, FontColorOverride = _palette.Fg });
                row.AddChild(new Label { Text = PresenceText(contact.Presence), FontColorOverride = _palette.FgMuted });
                button.AddChild(row);
                button.OnPressed += _ => ShowGroupMemberProfile(groupId, contact.UserId);
                list.AddChild(button);
            }
        }

        AuxiliaryPane.AddChild(ActionButton("leave-group", () =>
        {
            Command(PdaMessengerAction.Leave);
            RememberDraft();
            _recipientId = null;
            CloseAux();
            UpdatePaneVisibility();
        }));
    }

    private void ShowGroupMemberProfile(string groupId, string userId)
    {
        if (_state is not { } state || state.ActiveConversationId != groupId ||
            state.ActiveParticipants.Find(contact => contact.UserId == userId) is not { UserId: not null } member)
        {
            ShowGroupInfo(groupId);
            return;
        }

        ShowPersonalProfile(member, () => ShowGroupMemberProfile(groupId, userId), () => ShowGroupInfo(groupId));
    }

    private void ShowPersonalProfile(PdaMessengerContact peer, Action? rebuild = null, Action? back = null)
    {
        var returnToProfile = rebuild ?? ShowProfile;
        BeginAux(T("profile"), returnToProfile, back);
        var portrait = Portrait(peer, 72, "profile");
        portrait.HorizontalAlignment = HAlignment.Center;
        AuxiliaryPane.AddChild(portrait);
        foreach (var value in new[] { peer.Name, peer.FormatJobTitle(), PresenceText(peer.Presence) })
            AuxiliaryPane.AddChild(new Label { Text = value, Align = Label.AlignMode.Center, ClipText = true });

        if (_state is not { Self: { } self } state || self.UserId == peer.UserId)
            return;

        var row = new BoxContainer { SeparationOverride = 5, HorizontalAlignment = HAlignment.Center };
        row.AddChild(ActionButton("profile-message", () => { CloseAux(); SelectPeer(peer); }, clipText: false));

        // This profile can be open over a group; an action must name the private conversation explicitly.
        var privateId = PdaMessengerConversation.GetId(self.UserId, peer.UserId);
        if (state.Contacts.Exists(contact => contact.UserId == peer.UserId) ||
            state.Conversations.Exists(thread => !thread.IsGroup && thread.ConversationId == privateId))
        {
            var muted = state.MutedConversationIds.Contains(privateId);
            var sound = ActionButton("profile-mute", () =>
            {
                OnAction?.Invoke(new PdaMessengerCommand(muted ? PdaMessengerAction.Unmute : PdaMessengerAction.Mute, privateId));
                (back ?? CloseAux)();
            }, clipText: false);
            sound.ToolTip = T(muted ? "unmute" : "mute");
            row.AddChild(sound);
        }

        row.AddChild(ActionButton("profile-more", () => ShowProfileMore(peer, returnToProfile), clipText: false));
        AuxiliaryPane.AddChild(row);
    }

    private void ShowProfileMore(PdaMessengerContact peer, Action back)
    {
        BeginAux(T("profile-more"), () => ShowProfileMore(peer, back), back);
        var blocked = _state?.BlockedUserIds.Contains(peer.UserId) == true;
        AuxiliaryPane.AddChild(ActionButton(blocked ? "unblock" : "block", () =>
        {
            OnAction?.Invoke(new PdaMessengerSetBlocked(peer.UserId, !blocked));
            back();
        }));
    }
}

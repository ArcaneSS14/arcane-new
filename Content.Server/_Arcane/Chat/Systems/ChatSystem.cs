using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Popups;

namespace Content.Server.Chat.Systems;

/// <summary>
/// Prevents radio transmission while in critical condition or cuffed (Orion #339).
/// </summary>
public sealed partial class ChatSystem
{
    [Dependency] private SharedPopupSystem _arcanePopup = default!;

    /// <summary>
    /// Whether the source can talk on the radio. If not, the message is turned into a plain whisper.
    /// </summary>
    private bool TryUseRadio(EntityUid source, string radioMessage, ref string message, ref InGameICChatType type)
    {
        if (CanUseRadio(source))
            return true;

        message = radioMessage;
        type = InGameICChatType.Whisper;
        return false;
    }

    internal bool CanUseRadio(EntityUid source, bool quiet = false)
    {
        if (_mobStateSystem.IsCritical(source))
        {
            if (!quiet)
                _arcanePopup.PopupEntity(Loc.GetString("chat-manager-cannot-radio-while-critical"), source, source);
            return false;
        }

        if (TryComp<CuffableComponent>(source, out var cuffable) && cuffable.CuffedHandCount > 0)
        {
            if (!quiet)
                _arcanePopup.PopupEntity(Loc.GetString("chat-manager-cannot-radio-with-bound-hands"), source, source);
            return false;
        }

        return true;
    }
}

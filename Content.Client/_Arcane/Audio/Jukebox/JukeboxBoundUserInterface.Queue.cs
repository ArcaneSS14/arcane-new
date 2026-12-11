using Content.Shared.Audio.Jukebox;
using Robust.Shared.Audio.Components;

namespace Content.Client.Audio.Jukebox;

public sealed partial class JukeboxBoundUserInterface
{
    private void SetTime(float time, EntityUid audioStream)
    {
        if (!EntMan.TryGetComponent(Owner, out JukeboxComponent? jukebox) ||
            jukebox.AudioStream != audioStream ||
            !EntMan.TryGetComponent(audioStream, out AudioComponent? audioComp) ||
            !EntMan.TryGetNetEntity(audioStream, out var netStream))
            return;

        audioComp.PlaybackPosition = time;
        SendMessage(new JukeboxSetTimeMessage(time, netStream));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        switch (message)
        {
            case JukeboxQueueMoveRejectedMessage:
                _menu?.ShowQueueMoveRejected();
                break;
            case JukeboxVolumeRejectedMessage volume:
                _menu?.SetVolumeSlider(volume.Volume);
                break;
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is JukeboxQueueState queue)
            _menu?.SetQueue(queue);
    }
}

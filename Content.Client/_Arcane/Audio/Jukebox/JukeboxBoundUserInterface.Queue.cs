using Content.Shared.Audio.Jukebox;

namespace Content.Client.Audio.Jukebox;

public sealed partial class JukeboxBoundUserInterface
{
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

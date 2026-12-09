using Content.Shared.Audio.Jukebox;

namespace Content.Client.Audio.Jukebox;

public sealed partial class JukeboxBoundUserInterface
{
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is JukeboxQueueState queue)
            _menu?.SetQueue(queue);
    }
}

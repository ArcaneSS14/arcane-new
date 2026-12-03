using Content.Arcane.Client.IoC;
using Content.Arcane.Client.JoinQueue;
using Content.Arcane.Client.Serialization;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Client.Entry;

public sealed class EntryPoint : GameClient
{
    private JoinQueueManager? _queue;

    public override void PreInit()
    {
        Dependencies.Register<JoinQueueManager>();
        ClientContentIoC.Register(Dependencies);
    }

    public override void Init()
    {
        base.Init();
        Dependencies.Resolve<IPrototypeManager>().RegisterIgnore("achievement");

        Dependencies.BuildGraph();
    }

    public override void PostInit()
    {
        base.PostInit();
        _queue = Dependencies.Resolve<JoinQueueManager>();
        _queue.Initialize();

        new ComponentCopyWarmup().Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _queue?.Shutdown();
        base.Dispose(disposing);
    }
}

using Content.Shared.PDA;
// Arcane-Start
using Robust.Client.GameObjects;
using Robust.Shared.Analyzers;
// Arcane-End

namespace Content.Client.PDA;

// Arcane-Edit-Start: apply authoritative orientation changes to the open device window
public sealed partial class PdaSystem : SharedPdaSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PdaComponent, AfterAutoHandleStateEvent>(OnPdaOrientationState);
    }

    private void OnPdaOrientationState(Entity<PdaComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_ui.TryGetOpenUi<PdaBoundUserInterface>(ent.Owner, PdaUiKey.Key, out var bui))
            bui.RefreshDeviceOrientation();
    }
}
// Arcane-Edit-End

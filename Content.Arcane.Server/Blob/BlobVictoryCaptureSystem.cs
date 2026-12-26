using Content.Arcane.Common.Blob;
using Content.Arcane.Shared.Blob;
using Content.Shared.Station.Components;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Blob;

public sealed partial class BlobVictoryCaptureSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnGridCaptured(Entity<MapGridComponent> ent, ref BlobVictoryCaptureEvent args)
    {
        if (TerminatingOrDeleted(ent) || !HasComp<StationMemberComponent>(ent) || HasComp<BlobCapturedGridComponent>(ent))
            return;

        var capture = AddComp<BlobCapturedGridComponent>(ent);
        capture.Color = args.Color;
        Dirty(ent, capture);
    }
}

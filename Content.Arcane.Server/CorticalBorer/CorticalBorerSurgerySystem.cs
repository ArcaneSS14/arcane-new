// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.CorticalBorer;
using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps;

namespace Content.Arcane.Server.CorticalBorer;

public sealed partial class CorticalBorerSurgerySystem : EntitySystem
{
    [Dependency] private CorticalBorerSystem _borer = default!;

    [SubscribeLocalEvent]
    private void OnStep(Entity<SurgeryStepRemoveCorticalBorerComponent> ent, ref SurgeryStepEvent args)
    {
        if (!TryComp<CorticalBorerInfestedComponent>(args.Body, out var infected) ||
            !TryComp<CorticalBorerComponent>(infected.Borer, out var borer))
            return;

        if (!_borer.TryEjectBorer((infected.Borer.Owner, borer)))
            return;

        RaiseLocalEvent(infected.Borer.Owner, new CorticalBorerSurgicallyRemovedEvent());
    }
}

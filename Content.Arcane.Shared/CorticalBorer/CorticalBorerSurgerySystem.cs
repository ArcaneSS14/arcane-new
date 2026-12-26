// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Medical.Shared.Surgery.Steps;

namespace Content.Arcane.Shared.CorticalBorer;

public sealed partial class CorticalBorerSurgerySystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnCompleteCheck(Entity<SurgeryStepRemoveCorticalBorerComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (HasComp<CorticalBorerInfestedComponent>(args.Body))
            args.Cancelled = true;
    }
}

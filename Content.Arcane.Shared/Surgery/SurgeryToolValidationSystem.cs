// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Arcane.Shared.Surgery.Tools;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps;
using Content.Medical.Shared.Surgery.Tools;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Medical;

namespace Content.Arcane.Shared.Surgery;

public sealed partial class SurgeryToolValidationSystem : EntitySystem
{
    [Dependency] private SharedDefibrillatorSystem _defibrillator = default!;
    [Dependency] private SurgeryToolExamineSystem _examine = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SurgeryDefibrillatorComponent, SurgeryToolExaminedEvent>(_examine.OnExamined);
        SubscribeLocalEvent<SurgeryToolValidationComponent, SurgeryCanPerformStepEvent>(OnCheck,
            after: [typeof(SurgerySystem)]);
    }

    private void OnCheck(Entity<SurgeryToolValidationComponent> ent, ref SurgeryCanPerformStepEvent args)
    {
        if (args.IsInvalid || args.ValidTool == null || args.Tools is not { Count: > 0 })
            return;
        var ignore = CompOrNull<SurgeryToolComponent>(args.Tool)?.IgnoreToggle ?? false;
        if (!ignore && TryComp<ItemToggleComponent>(args.Tool, out var toggle) && toggle.OnUse && !toggle.Activated)
        {
            args.Invalid = StepInvalidReason.ToolInvalid;
            args.Popup = Loc.GetString("surgery-tool-turn-on");
            return;
        }

        if (HasComp<SurgeryDefibrillatorComponent>(args.Tool) &&
            !_defibrillator.CanZap(args.Tool, args.Body, args.DoPopup ? args.User : null))
            args.Invalid = StepInvalidReason.ToolInvalid;
    }

    [SubscribeLocalEvent]
    private void OnRevivalComplete(Entity<SurgeryRevivalStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (CompOrNull<Content.Shared.Mobs.Components.MobStateComponent>(args.Body)?.CurrentState == Content.Shared.Mobs.MobState.Dead)
            args.Cancelled = true;
    }
}

using Content.Arcane.Shared.Mech;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Mech;

public sealed partial class ReticenceSupplySystem : EntitySystem
{
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly ProtoId<StackPrototype> Telecrystal = "Telecrystal";

    public override void Initialize()
    {
        SubscribeLocalEvent<ReticenceSupplyComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<ReticenceSupplyComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack) || stack.StackTypeId != Telecrystal)
            return;

        args.Handled = true;
        if (ent.Comp.Ordered)
        {
            _popup.PopupEntity(Loc.GetString("arcane-reticence-supply-already-ordered"), ent, args.User);
            return;
        }

        if (!TryComp<MechComponent>(ent, out var mech) || mech.Broken || mech.Integrity <= 0 ||
            TerminatingOrDeleted(ent))
            return;

        var transform = Transform(ent);
        var coordinates = transform.Coordinates;
        if (transform.MapID == MapId.Nullspace || !coordinates.IsValid(EntityManager))
            return;

        if (stack.Unlimited || !_stacks.TryUse((args.Used, stack), ent.Comp.TelecrystalCost))
        {
            _popup.PopupEntity(Loc.GetString("arcane-reticence-supply-insufficient", ("cost", ent.Comp.TelecrystalCost)),
                ent, args.User);
            return;
        }

        ent.Comp.Ordered = true;
        Spawn(ent.Comp.Pod, coordinates);
        _popup.PopupEntity(Loc.GetString("arcane-reticence-supply-incoming"), ent, args.User);
    }
}

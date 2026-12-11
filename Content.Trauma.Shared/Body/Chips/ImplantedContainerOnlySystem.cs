using Content.Shared.Body;
using Robust.Shared.Containers;

namespace Content.Trauma.Shared.Body.Chips;

public sealed partial class ImplantedContainerOnlySystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;

    [SubscribeLocalEvent]
    private void OnInsert(Entity<ImplantedContainerOnlyComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (Blocks(ent, args.Container.ID))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnRemove(Entity<ImplantedContainerOnlyComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (Blocks(ent, args.Container.ID))
            args.Cancel();
    }

    private bool Blocks(Entity<ImplantedContainerOnlyComponent> ent, string container)
        => ent.Comp.ContainerIds.Contains(container) && _body.GetBody(ent.Owner) == null;
}

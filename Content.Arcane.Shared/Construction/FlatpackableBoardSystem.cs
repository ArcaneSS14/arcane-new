using Content.Arcane.Common.Construction;

namespace Content.Arcane.Shared.Construction;

public sealed class FlatpackableBoardSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FlatpackableBoardComponent, GetFlatpackPrototypeEvent>(OnGetPrototype);
    }

    private void OnGetPrototype(Entity<FlatpackableBoardComponent> ent, ref GetFlatpackPrototypeEvent args)
        => args.Prototype ??= ent.Comp.Prototype;
}

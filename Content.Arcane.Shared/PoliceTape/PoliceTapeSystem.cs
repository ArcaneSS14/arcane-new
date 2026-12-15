using Content.Shared.Doors;

namespace Content.Arcane.Shared.PoliceTape;

[RegisterComponent]
public sealed partial class PoliceTapeRollComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class PoliceTapeAttachedComponent : Component
{
    [DataField] public EntityUid? Visual;
    [DataField] public string? StampName;
    [DataField] public string? StampState;
    [DataField] public Color StampColor;
}

[RegisterComponent]
public sealed partial class PoliceTapeVisualComponent : Component;

[Serializable, NetSerializable]
public enum PoliceTapeVisuals : byte
{
    StampColor,
}

public sealed partial class PoliceTapeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PoliceTapeAttachedComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
    }

    private static void OnBeforeDoorOpened(Entity<PoliceTapeAttachedComponent> ent, ref BeforeDoorOpenedEvent args)
        => args.Cancel();
}

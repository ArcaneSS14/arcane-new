using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Augments;

[RegisterComponent]
public sealed partial class DeployableArmComponent : Component
{
    /// <summary>
    /// Prototype of the item deployed from the arm and stored in the augment while retracted.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId ItemPrototype;

    /// <summary>
    /// Cached module item, reused on deployment and recreated if deleted.
    /// </summary>
    [DataField]
    public EntityUid? Item;

    /// <summary>
    /// Container on the augment that holds the module item while retracted.
    /// </summary>
    [DataField]
    public string ContainerId = "laser_arm";

    /// <summary>
    /// Action prototype granted to the host while the organ is enabled to extend or retract the module.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId ToggleAction;

    /// <summary>
    /// Cached entity of this module's toggle action.
    /// </summary>
    [DataField]
    public EntityUid? Action;

    /// <summary>
    /// Sound played when the module item is successfully deployed into the host's hand.
    /// </summary>
    [DataField]
    public SoundSpecifier ExtendSound = new SoundPathSpecifier("/Audio/_Goobstation/Weapons/Effects/nanotrasenenergyon.ogg");

    /// <summary>
    /// Sound played when the module item is returned to the augment's container.
    /// </summary>
    [DataField]
    public SoundSpecifier RetractSound = new SoundPathSpecifier("/Audio/_Goobstation/Weapons/Effects/nanotrasenenergyoff.ogg");

    /// <summary>
    /// Probability from 0 to 1 that an EMP permanently breaks the installed module; zero disables this effect.
    /// </summary>
    [DataField]
    public float EmpBreakChance;

    /// <summary>
    /// Damage applied to the body part containing the module when an EMP permanently breaks it.
    /// </summary>
    [DataField]
    public DamageSpecifier EmpDamage = new();

    /// <summary>
    /// Fire stacks added to the host, with ignition enabled, when an EMP permanently breaks the module.
    /// </summary>
    [DataField]
    public float EmpFireStacks = 15f;

    /// <summary>
    /// Sound played at the host when an EMP permanently breaks the module.
    /// </summary>
    [DataField]
    public SoundSpecifier EmpSound = new SoundPathSpecifier("/Audio/Effects/flash_bang.ogg");

    /// <summary>
    /// Whether the module is permanently broken and can no longer extend its item.
    /// </summary>
    [DataField]
    public bool Broken;
}

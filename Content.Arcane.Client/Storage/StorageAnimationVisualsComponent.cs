using Robust.Client.Graphics;
using Robust.Shared.Audio;

namespace Content.Arcane.Client.Storage;

/// <summary>
/// Opts compatible storage artwork into a reversible, client-only door transition.
/// </summary>
[RegisterComponent, Access(typeof(StorageAnimationSystem))]
public sealed partial class StorageAnimationVisualsComponent : Component
{
    /// <summary>
    /// Only these RSI paths may use this geometry, including after repainting.
    /// </summary>
    [DataField(required: true)]
    public HashSet<ResPath> Sprites = [];

    /// <summary>
    /// Only these open states contain a separate compatible door.
    /// </summary>
    [DataField(required: true)]
    public HashSet<string> OpenStates = [];

    /// <summary>
    /// Open states whose single door layer contains two outward-swinging leaves.
    /// </summary>
    [DataField]
    public HashSet<string> DoubleDoorStates = [];

    [DataField]
    public Vector2 LeftHinge = new(-9.5f / 32f, 0);

    [DataField]
    public Vector2 RightHinge = new(8.5f / 32f, 0);

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(0.2);

    /// <summary>
    /// Spatial sounds played when the door or lid finishes opening or closing.
    /// </summary>
    [DataField]
    public SoundSpecifier? OpenFinishSound;

    [DataField]
    public SoundSpecifier? CloseFinishSound;

    /// <summary>
    /// Hinge in sprite-local metres, before the owner's sprite offset.
    /// </summary>
    [DataField]
    public Vector2 Hinge = new(-6.5f / 32f, 0);

    /// <summary>
    /// Geometry overrides for differently sized crate artwork.
    /// </summary>
    [DataField]
    public Dictionary<ResPath, Vector2> Hinges = [];

    /// <summary>
    /// Row separating lid tint from stationary body tint in composite overlay states.
    /// </summary>
    [DataField]
    public Dictionary<ResPath, int> OverlayCutoffs = [];

    /// <summary>
    /// Composite mouth artwork: rows below this point stay on the body.
    /// </summary>
    [DataField]
    public Dictionary<ResPath, int> BodyCutoffs = [];

    public Vector2 ResolvedHinge;
    public int OverlayCutoff;
    public EntityUid? FixedOverlay;
    public int BodyCutoff;
    public int? HiddenBaseLayer;
    public Texture? FrontTexture;
    public Texture? BackTexture;
    public bool DoubleDoors;
    public EntityUid? RightDoor;
    public Texture? RightFrontTexture;
    public Texture? RightBackTexture;
    public readonly List<StorageAnimationLayer> RightLayers = [];

    [DataField]
    public float OpenAngle = 140f;

    [DataField]
    public float Squish = 0.2f;

    /// <summary>
    /// Lift a crate lid instead of swinging a closet door sideways.
    /// </summary>
    [DataField]
    public bool Lid;

    public bool AppearanceInitialized;
    public bool Open;
    public bool Active;
    public float Phase;
    public EntityUid? Door;
    public int DoorLayer;
    public string ClosedState = string.Empty;
    public string OpenState = string.Empty;
    public readonly List<StorageAnimationLayer> Layers = [];

    /// <summary>
    /// Visible world entities retained only until this closing transition finishes.
    /// </summary>
    public readonly Dictionary<EntityUid, EntityUid> ClosingContents = [];
}

public readonly record struct StorageAnimationLayer(int Index, Vector2 Offset, Angle Rotation, Vector2 Scale, bool Visible, bool BackOnly = false);

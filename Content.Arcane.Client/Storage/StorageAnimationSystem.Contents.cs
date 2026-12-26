using Content.Client.Graphics;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Map.Components;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Arcane.Client.Storage;

public sealed partial class StorageAnimationSystem
{
    private const string ContentsMaskId = "arcane-storage-contents";
    private static readonly ProtoId<ShaderPrototype> ContentsMaskShader = "ArcaneStorageContentsMask";

    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    // Only storages which received a visible world entity need validation. No nearby-entity scan.
    private readonly HashSet<EntityUid> _contentOwners = [];
    private readonly List<EntityUid> _removeContents = [];
    private readonly List<EntityUid> _removeOwners = [];

    private void InitializeContents()
    {
        SubscribeLocalEvent<SpriteComponent, MoveEvent>(OnContentMoved);
        SubscribeLocalEvent<StorageClosingContentComponent, BeforePostShaderRenderEvent>(OnContentsRender);
        SubscribeLocalEvent<StorageClosingContentComponent, InsertIntoEntityStorageAttemptEvent>(OnCopyInsertAttempt);
    }

    private void OnCopyInsertAttempt(Entity<StorageClosingContentComponent> ent, ref InsertIntoEntityStorageAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnContentMoved(EntityUid uid, SpriteComponent sprite, ref MoveEvent args)
    {
        if (!args.ParentChanged
            || !TryComp<StorageAnimationVisualsComponent>(args.NewPosition.EntityId, out var animation)
            || !animation.AppearanceInitialized || !animation.Open && !animation.Active
            || animation.ClosingContents.ContainsKey(uid))
            return;

        var storage = args.NewPosition.EntityId;
        // Only entities previously loose in the world may leave a visual copy. In particular,
        // joining PVS with an already closed locker must never expose its hidden contents.
        if (!sprite.Visible || sprite.ContainerOccluded || sprite.Color.A <= 0
            || !HasComp<EntityStorageComponent>(storage)
            || !(HasComp<MapGridComponent>(args.OldPosition.EntityId) || HasComp<MapComponent>(args.OldPosition.EntityId))
            || !args.OldPosition.IsValid(EntityManager)
            || (MetaData(uid).Flags & MetaDataFlags.Detached) != 0
            || MetaData(uid).VisibilityMask != MetaData(storage).VisibilityMask
            || TryComp<StealthComponent>(uid, out var stealth) && stealth.Enabled
            || TryComp<StealthComponent>(storage, out var storageStealth) && storageStealth.Enabled)
            return;

        var oldRotation = args.OldRotation + _transform.GetWorldRotation(args.OldPosition.EntityId);
        var coordinates = _transform.ToCoordinates(storage, _transform.ToMapCoordinates(args.OldPosition));
        var copy = Spawn(null, coordinates);
        var copySprite = AddComp<SpriteComponent>(copy);
        _sprite.CopySprite((uid, sprite), (copy, copySprite));
        _sprite.SetVisible((copy, copySprite), false);
        _sprite.SetContainerOccluded((copy, copySprite), false);
        _sprite.RemovePostShader((copy, copySprite), ContentPostShaderIds.InteractionOutline);
        _transform.SetLocalRotationNoLerp(copy, oldRotation - _transform.GetWorldRotation(storage));
        AddComp<StorageClosingContentComponent>(copy).Storage = storage;
        animation.ClosingContents.Add(uid, copy);
        _contentOwners.Add(storage);
    }

    private void UpdateContents()
    {
        _removeOwners.Clear();
        foreach (var owner in _contentOwners)
        {
            if (!TryComp<StorageAnimationVisualsComponent>(owner, out var animation))
            {
                _removeOwners.Add(owner);
                continue;
            }

            if (!animation.Active || animation.Open
                || !TryComp<EntityStorageComponent>(owner, out var storage)
                || !TryComp<SpriteComponent>(owner, out var ownerSprite)
                || !ownerSprite.Visible || ownerSprite.ContainerOccluded
                || (MetaData(owner).Flags & MetaDataFlags.Detached) != 0)
            {
                ClearContents(owner, animation, removeOwner: false);
                _removeOwners.Add(owner);
                continue;
            }

            _removeContents.Clear();
            foreach (var (source, copy) in animation.ClosingContents)
            {
                if (TerminatingOrDeleted(source) || !storage.Contents.Contains(source)
                    || !TryComp<SpriteComponent>(copy, out var sprite))
                {
                    DeleteContent(copy);
                    _removeContents.Add(source);
                    continue;
                }

                if (!_sprite.HasPostShader((copy, sprite), ContentsMaskId))
                {
                    if (ownerSprite.BaseRSI == null || !ownerSprite.BaseRSI.TryGetState(animation.ClosedState, out var state))
                    {
                        DeleteContent(copy);
                        _removeContents.Add(source);
                        continue;
                    }
                    // TG closets retain appearance clones behind the door and alpha-mask them
                    // with the closed door silhouette (closets.dm, animate_door). Real contents
                    // stay inserted immediately. The extra render pass exists only while closing.
                    var mask = state.Icons[0][0];
                    var shader = _prototypes.Index(ContentsMaskShader).InstanceUnique();
                    shader.SetParameter("maskTexture", mask.SourceTexture);
                    var region = mask.SubRegion;
                    shader.SetParameter("maskRegion", new Vector4(region.Left / mask.SourceTexture.Width,
                        1f - region.Top / mask.SourceTexture.Height, region.Width / mask.SourceTexture.Width,
                        -region.Height / mask.SourceTexture.Height));
                    _sprite.SetPostShader((copy, sprite), new SpriteComponent.PostShaderArgs(ContentsMaskId, shader)
                    {
                        RaiseShaderEvent = true,
                    });
                }
                var depth = animation.Lid
                    ? ownerSprite.DrawDepth + (animation.FixedOverlay != null ? 2 : 1)
                    : (int) DrawDepth.BelowMobs - 1;
                _sprite.SetDrawDepth((copy, sprite), depth);
                _sprite.SetVisible((copy, sprite), true);
            }
            foreach (var source in _removeContents)
                animation.ClosingContents.Remove(source);
            if (animation.ClosingContents.Count == 0)
                _removeOwners.Add(owner);
        }
        foreach (var owner in _removeOwners)
            _contentOwners.Remove(owner);
    }

    private void OnContentsRender(Entity<StorageClosingContentComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id != ContentsMaskId || args.Viewport.Eye is not { } eye
            || !TryComp<StorageAnimationVisualsComponent>(ent.Comp.Storage, out var animation)
            || !TryComp<SpriteComponent>(ent.Comp.Storage, out var owner)
            || !_sprite.TryGetLayer((ent.Comp.Storage, owner), animation.DoorLayer, out var layer, false)
            || owner.BaseRSI == null || !owner.BaseRSI.TryGetState(animation.ClosedState, out var state))
            return;

        var (position, rotation) = _transform.GetWorldPositionRotation(ent.Comp.Storage);
        var worldToScreen = args.Viewport.GetWorldToLocalMatrix();
        var maskToScreen = layer.LocalMatrix * owner.LocalMatrix
                           * Matrix3x2.CreateRotation((float) (owner.NoRotation ? -eye.Rotation : rotation).Theta)
                           * Matrix3x2.CreateTranslation(position) * worldToScreen;
        if (!Matrix3x2.Invert(maskToScreen, out var screenToMask))
            return;

        var (copyPosition, copyRotation) = _transform.GetWorldPositionRotation(ent.Owner);
        var bounds = worldToScreen.TransformBox(_sprite.CalculateBounds((ent.Owner, args.Sprite), copyPosition, copyRotation, eye.Rotation));
        // Post-shader UVs describe the intermediate sprite texture, centred at an integer
        // viewport pixel. Convert them back to the stationary door mask, including camera rotation.
        var center = (Vector2i) bounds.Center;
        var maskSize = (Vector2) state.Size / EyeManager.PixelsPerMeter;
        var fragmentToMask = Matrix3x2.CreateScale(1f, -1f) * Matrix3x2.CreateTranslation(center)
                             * screenToMask * Matrix3x2.CreateScale(1f / maskSize.X, -1f / maskSize.Y)
                             * Matrix3x2.CreateTranslation(0.5f, 0.5f);
        if (ent.Comp.MaskTransform == fragmentToMask)
            return;
        ent.Comp.MaskTransform = fragmentToMask;
        args.Shader.SetParameter("maskX", new Vector3(fragmentToMask.M11, fragmentToMask.M21, fragmentToMask.M31));
        args.Shader.SetParameter("maskY", new Vector3(fragmentToMask.M12, fragmentToMask.M22, fragmentToMask.M32));
    }

    private void ClearContents(EntityUid owner, StorageAnimationVisualsComponent animation, bool removeOwner = true)
    {
        foreach (var copy in animation.ClosingContents.Values)
            DeleteContent(copy);
        animation.ClosingContents.Clear();
        if (removeOwner)
            _contentOwners.Remove(owner);
    }

    private void DeleteContent(EntityUid copy)
    {
        if (TerminatingOrDeleted(copy))
            return;
        _sprite.SetVisible(copy, false);
        QueueDel(copy);
    }
}

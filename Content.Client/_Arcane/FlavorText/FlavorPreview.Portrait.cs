using Content.Client.Sprites;
using Content.Shared.Body;
using Robust.Client.GameObjects;

namespace Content.Client.FlavorText;

public sealed partial class FlavorPreview
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly SpritePortrait _portrait = new();
    private EntityUid? _portraitSource;

    private void RefreshPortrait()
    {
        if (!VisibleInTree)
            return;

        if (_portraitSource is not { } source ||
            !_entities.TryGetComponent<SpriteComponent>(source, out var sprite) ||
            !_entities.HasComponent<VisualBodyComponent>(source))
        {
            _portrait.Clear(_entities);
            CharacterView.SetEntity(_portraitSource);
            return;
        }

        CharacterView.SetEntity(_portrait.Capture(_entities, (source, sprite), Directions[_direction]));
        CharacterView.InvalidateMeasure();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        RefreshPortrait();
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (newVisible)
            RefreshPortrait();
        else
            ReleasePortrait();
    }

    protected override void ExitedTree()
    {
        ReleasePortrait();
        base.ExitedTree();
    }

    private void ReleasePortrait()
    {
        CharacterView.SetEntity(null);
        _portrait.Clear(_entities);
    }
}

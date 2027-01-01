using Content.Client.Sprites;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;

namespace Content.Client.Examine;

public sealed partial class ExamineSystem
{
    private readonly SpritePortrait _examinePortrait = new();

    private EntityUid CreateExaminePortrait(EntityUid target, SpriteComponent sprite)
    {
        return HasComp<HumanoidProfileComponent>(target)
            ? _examinePortrait.Capture(EntityManager, (target, sprite), Direction.South)
            : target;
    }

    private void ReleaseExaminePortrait()
        => _examinePortrait.Clear(EntityManager);
}

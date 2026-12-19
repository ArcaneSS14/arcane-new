#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Sprites;
using Content.Shared.Doors.Components;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._Arcane.EnvironmentThemes;

public sealed partial class EnvironmentThemeTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task MovingLightHalosRetainTheirTranslucentPixels(bool closing)
    {
        await Client.WaitAssertion(() =>
        {
            var root = new ResPath("/Textures/_Arcane/EnvironmentThemes/Old/Doors/Airlocks/Effects/standard.rsi");
            using var referenceStream = _resources.ContentFileRead(root / "opening_unlit.png");
            using var movingStream = _resources.ContentFileRead(root / (closing ? "closing_unlit.png" : "opening_unlit.png"));
            using var reference = Image.Load<Rgba32>(referenceStream);
            using var moving = Image.Load<Rgba32>(movingStream);
            var offsets = closing
                ? new[] { 12, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }
                : new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 11, 12 };
            var columns = moving.Width / 32;
            for (var frame = 0; frame < offsets.Length; frame++)
            {
                for (var x = 2; x <= 14; x++)
                {
                    for (var y = 29; y <= 31; y++)
                    {
                        var expected = reference[x, y];
                        var targetX = x - offsets[frame];
                        if (expected.A is 0 or 255 || targetX < 0)
                            continue;
                        var actual = moving[frame % columns * 32 + targetX, frame / columns * 32 + y];
                        Assert.That(actual, Is.EqualTo(expected), $"Halo frame {frame}, source ({x}, {y})");
                    }
                }
            }
        });
    }

    [TestCase("airlock-base", false)]
    [TestCase("airlock-base", true)]
    [TestCase("centcomm-base", false)]
    [TestCase("centcomm-base", true)]
    [TestCase("syndicate-base", false)]
    [TestCase("syndicate-base", true)]
    public async Task MovingLeafDecorationRetainsItsClosedPosePixels(string atlas, bool closing)
    {
        await Client.WaitAssertion(() =>
        {
            var root = new ResPath($"/Textures/_Arcane/EnvironmentThemes/Old/Doors/Airlocks/Standard/{atlas}.rsi");
            using var closedStream = _resources.ContentFileRead(root / "closed.png");
            using var movingStream = _resources.ContentFileRead(root / (closing ? "closing.png" : "opening.png"));
            using var closed = Image.Load<Rgba32>(closedStream);
            using var moving = Image.Load<Rgba32>(movingStream);
            var offsets = closing
                ? new[] { 12, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }
                : new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 11, 12 };
            var columns = moving.Width / closed.Width;
            for (var frame = 0; frame < offsets.Length; frame++)
            {
                for (var y = 5; y <= 15; y++)
                {
                    for (var x = 4; x <= 13; x++)
                    {
                        var targetX = x - offsets[frame];
                        if (targetX < 2) // The stationary jamb occludes the retracted decoration.
                            continue;
                        var expected = closed[x, y];
                        var actual = moving[frame % columns * closed.Width + targetX, frame / columns * closed.Height + y];
                        Assert.That(actual, Is.EqualTo(expected), $"{atlas}: frame {frame}, decoration pixel ({x}, {y})");
                    }
                }
            }
        });
    }

    [Test]
    public async Task AllThemedAirlockClipsFinishWithinNativeAnimationWindows()
    {
        await Client.WaitAssertion(() =>
        {
            var sources = CProtoMan.Index(OldAirlocks).AirlockRules.Select(rule => rule.SourceBodyRsi).ToHashSet();
            var entities = new List<EntityUid>();
            var checkedDoors = 0;
            try
            {
                foreach (var prototype in CProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (prototype.Abstract || !prototype.TryComp<SpriteComponent>(out _, CEntMan.ComponentFactory)
                        || PrototypeSpriteHelpers.GetBaseRsiPath(CProtoMan, prototype) is not { } native || !sources.Contains(native))
                        continue;
                    entities.Add(CSpawn(prototype.ID));
                }

                _themes.ApplyTheme(OldEnvironment.Id);
                foreach (var uid in entities)
                {
                    if (!CEntMan.TryGetComponent<DoorComponent>(uid, out var door))
                        continue;
                    checkedDoors++;
                    foreach (var opening in new[] { true, false })
                    {
                        var animation = (Animation) (opening ? door.OpeningAnimation : door.ClosingAnimation);
                        var name = opening ? door.OpeningSpriteState : door.ClosingSpriteState;
                        var body = Layer(uid, DoorVisualLayers.Base);
                        Assert.That(body.ActualRsi!.TryGetState(name, out var state), Is.True);
                        var duration = NativePath(CComp<SpriteComponent>(uid)).ToString().EndsWith("/triple_glass_airlock.rsi") ? 0.68 : 0.6;
                        Assert.That(state!.AnimationLength, Is.EqualTo(duration).Within(0.00001));
                        Assert.That(state.AnimationLength, Is.LessThanOrEqualTo(animation.Length.TotalSeconds + 0.00001),
                            $"{CToPrettyString(uid)}/{name}: the complete RSI must fit the native animation window.");
                    }
                }
                Assert.That(checkedDoors, Is.GreaterThan(0));
            }
            finally
            {
                _themes.ApplyTheme(NativeEnvironment.Id);
                foreach (var uid in entities)
                    CEntMan.DeleteEntity(uid);
            }
        });
    }
}

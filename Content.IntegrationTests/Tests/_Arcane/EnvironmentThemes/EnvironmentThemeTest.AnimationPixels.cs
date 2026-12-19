#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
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
    [TestCase("Glass/shuttle-base", "C58DECA81389BE5136BEC128BC26D7CF810553D2EFC4757F472563E5547CF61A", "0A74CC6CFADC073DFFB2F671D2BC86A6675BD7A1CF9353D8FA71EB9346E514F9")]
    [TestCase("Glass/shuttle-syndicate", "0E84C6686C1F4A7BA4C5355586E63B59668D93BD55AF6C26ED10F80F14B9FFD2", "B08BD711BEEDC5EEA33F67F1C1689578785952CCE81D73E2D5B92540DABF8A31")]
    [TestCase("Standard/shuttle-base", "7239F9B8EECF105B2EEA45D736ACDEE7895E4E3F775198BD75183F1E0AD03473", "9900F36AE66305A9B4566FB2566B6C6EFD906CA91C43225061CF6613C02A7544")]
    [TestCase("Standard/shuttle-syndicate", "B77FCB683852FF4E3D1E4BD7FB887F1DAE5D132056B8004FBE22992B5AC59BE4", "BA6ED2760AAD0AC71F9C74C1B0AC203B74A6109EF4A6688CDFDC6ED6DF545BC2")]
    [TestCase("Standard/shuttle-xenoborg", "89122AB9D464B518F955CE4453985B406B5FB84FF95F814696202599DB472EC3", "0D67C34342BD1D810366AF17004D5878FF3DEA0957493B31889623D229C2A7E4")]
    public async Task DockingLeafKeyframesMatchPinnedSource(string atlas, string openingHash, string closingHash)
    {
        await Client.WaitAssertion(() =>
        {
            // Concatenated RGBA of the eight original frames from Old Arcane fccc709a1ee4.
            foreach (var (name, expected, indices) in new[]
                     {
                         ("opening", openingHash, new[] { 0, 2, 5, 7, 9, 11, 13, 15 }),
                         ("closing", closingHash, new[] { 0, 2, 4, 6, 8, 10, 13, 15 }),
                     })
            {
                var path = new ResPath($"/Textures/_Arcane/EnvironmentThemes/Old/Doors/Airlocks/{atlas}.rsi/{name}.png");
                using var stream = _resources.ContentFileRead(path);
                using var image = Image.Load<Rgba32>(stream);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var columns = image.Width / 32;
                var row = new byte[32 * 4];
                foreach (var index in indices)
                {
                    for (var y = 0; y < 32; y++)
                    {
                        for (var x = 0; x < 32; x++)
                        {
                            var pixel = image[index % columns * 32 + x, index / columns * 32 + y];
                            row[x * 4] = pixel.R;
                            row[x * 4 + 1] = pixel.G;
                            row[x * 4 + 2] = pixel.B;
                            row[x * 4 + 3] = pixel.A;
                        }
                        hash.AppendData(row);
                    }
                }
                Assert.That(Convert.ToHexString(hash.GetHashAndReset()), Is.EqualTo(expected), $"{atlas}/{name}: original keyframes changed");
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

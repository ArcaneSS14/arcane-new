#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Content.Arcane.Client.EnvironmentThemes;
using Content.Shared.Doors.Components;
using Content.Shared.SprayPainter.Prototypes;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.EnvironmentThemes;

public sealed partial class EnvironmentThemeTest
{
    [TestPrototypes]
    private const string HistoricalSkinChild = """
- type: entity
  id: EnvironmentThemeStandardGlassChildTest
  parent: AirlockStandardGlass
""";

    [Test]
    public async Task HistoricalSkinsDistinguishPrototypesSharingNativeAtlases()
    {
        await Client.WaitAssertion(() =>
        {
            const string root = "_Arcane/EnvironmentThemes/OldArcane/";
            var cases = new Dictionary<string, string>
            {
                ["AirlockGlass"] = "Structures/Doors/Airlocks/Glass/airlock-base.rsi",
                ["AirlockAssemblyGlass"] = "Structures/Doors/Airlocks/Glass/airlock-base.rsi",
                ["AirlockStandardGlass"] = "Structures/Doors/Airlocks/Glass/standard-base.rsi",
                ["AirlockChapelStandardGlassLocked"] = "Structures/Doors/Airlocks/Glass/standard-base.rsi",
                ["EnvironmentThemeStandardGlassChildTest"] = "Structures/Doors/Airlocks/Glass/standard-base.rsi",
                ["XenoborgWindow"] = "Structures/Windows/xenoborg.rsi",
                ["BlastDoorXenoborg"] = "Structures/Doors/Shutters/xenoborg_blastdoor.rsi",
                ["BlastDoorXenoborgOpen"] = "Structures/Doors/Shutters/xenoborg_blastdoor.rsi",
                ["BlastDoor"] = "Structures/Doors/Shutters/blastdoor.rsi",
            };
            foreach (var (role, file) in new[]
                     {
                         ("Captain", "captain"), ("ChiefMedicalOfficer", "cmo"), ("ChiefEngineer", "ce"),
                         ("HeadOfSecurity", "hos"), ("ResearchDirector", "rd"), ("HeadOfPersonnel", "hop"),
                         ("Quartermaster", "qm"), ("Lawyer", "lawyer"), ("Janitor", "janitor"),
                     })
            {
                var owner = role == "Janitor" ? "_Goobstation" : "_Orion";
                cases.Add($"Airlock{role}Locked", $"{owner}/Structures/Doors/Airlocks/Standard/{file}.rsi");
                cases.Add($"Airlock{role}GlassLocked", $"{owner}/Structures/Doors/Airlocks/Glass/{file}.rsi");
            }

            foreach (var (prototype, path) in cases)
            {
                var uid = CSpawn(prototype);
                try
                {
                    var sprite = CComp<SpriteComponent>(uid);
                    var native = sprite.BaseRSI;
                    _themes.ApplyTheme(OldEnvironment.Id);
                    Assert.That(sprite.BaseRSI, Is.SameAs(Rsi(new ResPath(root + path))), prototype);
                    AssertValidLayers(uid);
                    _themes.ApplyTheme(NativeEnvironment.Id);
                    Assert.That(sprite.BaseRSI, Is.SameAs(native), prototype);
                    AssertValidLayers(uid);
                }
                finally
                {
                    CEntMan.DeleteEntity(uid);
                    _themes.ApplyTheme(NativeEnvironment.Id);
                }
            }
        });
    }

    [TestCase("airlock-base", "A8CC7A9C10F22ADC1515576A3A3485AFCA2FFA947031EE01B13A5D9CD09667DE")]
    [TestCase("standard-base", "BAC3219B8E33F44A48174A67EC00A162A6D5148F656EE6DC877AA0B35F2A1AAE")]
    public async Task GlassFacadesRetainTheirDistinctHistoricalPngBytes(string atlas, string expected)
    {
        await Client.WaitAssertion(() =>
        {
            var path = new ResPath($"/Textures/_Arcane/EnvironmentThemes/OldArcane/Structures/Doors/Airlocks/Glass/{atlas}.rsi/closed.png");
            using var stream = _resources.ContentFileRead(path);
            Assert.That(Convert.ToHexString(SHA256.HashData(stream)), Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task PaintingSharedAtlasesReevaluatesTheRequestedPrototype()
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CSpawn("AirlockCaptainLocked");
            try
            {
                var sprite = CComp<SpriteComponent>(uid);
                _themes.ApplyTheme(OldEnvironment.Id);
                const string root = "_Arcane/EnvironmentThemes/OldArcane/";
                foreach (var (paint, target) in new[]
                         {
                             ("AirlockCommand", "Structures/Doors/Airlocks/Standard/command-base.rsi"),
                             ("AirlockCaptainLocked", "_Orion/Structures/Doors/Airlocks/Standard/captain.rsi"),
                             ("AirlockGlass", "Structures/Doors/Airlocks/Glass/airlock-base.rsi"),
                             ("AirlockStandardGlass", "Structures/Doors/Airlocks/Glass/standard-base.rsi"),
                             ("AirlockGlass", "Structures/Doors/Airlocks/Glass/airlock-base.rsi"),
                         })
                {
                    _appearance.SetData(uid, PaintableVisuals.Prototype, paint);
                    _appearance.OnChangeData(uid, sprite);
                    Assert.That(sprite.BaseRSI, Is.SameAs(Rsi(new ResPath(root + target))), paint);
                    AssertValidLayers(uid);
                }

                // A skin omitted by the active theme must restore its native body, effects and rendering policy.
                _themes.ApplyTheme("EnvironmentThemeSparseTest");
                _appearance.SetData(uid, PaintableVisuals.Prototype, "AirlockJanitor");
                _appearance.OnChangeData(uid, sprite);
                var janitor = CSpawn("AirlockJanitor");
                try
                {
                    var nativeJanitor = CComp<SpriteComponent>(janitor);
                    Assert.That(sprite.BaseRSI, Is.SameAs(nativeJanitor.BaseRSI));
                    Assert.That(sprite.GranularLayersRendering, Is.EqualTo(nativeJanitor.GranularLayersRendering));
                    Assert.That(Layer(uid, DoorVisualLayers.BaseUnlit).RSI,
                        Is.SameAs(Layer(janitor, DoorVisualLayers.BaseUnlit).RSI));
                    Assert.That(((Animation) CComp<DoorComponent>(uid).OpeningAnimation).AnimationTracks.All(track => track is AnimationTrackSpriteFlick), Is.True);
                    AssertValidLayers(uid);
                }
                finally
                {
                    CEntMan.DeleteEntity(janitor);
                }
            }
            finally
            {
                CEntMan.DeleteEntity(uid);
            }
        });
    }

    [TestCase("Airlock", true)]
    [TestCase("AirlockGlass", true)]
    [TestCase("AirlockAssemblyGlass", true)]
    [TestCase("AirlockJanitor", true)]
    [TestCase("DoubleGlassAirlock", false)]
    [TestCase("TripleGlassAirlock", false)]
    [TestCase("DoubleGlassAirlockAssembly", false)]
    [TestCase("TripleGlassAirlockAssembly", false)]
    public async Task OrdinaryFacadesSnapAndWideFacadesRotateWithTheirOpening(string prototype, bool snap)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CSpawn(prototype);
            try
            {
                var sprite = CComp<SpriteComponent>(uid);
                var granular = sprite.GranularLayersRendering;
                var native = sprite.AllLayers.Cast<SpriteComponent.Layer>()
                    .ToDictionary(layer => layer, layer => layer.RenderingStrategy);
                var rotation = CComp<TransformComponent>(uid).LocalRotation;
                _themes.ApplyTheme(OldEnvironment.Id);
                var body = CEntMan.HasComponent<DoorComponent>(uid)
                    ? Layer(uid, DoorVisualLayers.Base)
                    : sprite.AllLayers.Cast<SpriteComponent.Layer>().First();
                Assert.That(sprite.GranularLayersRendering, Is.True);
                Assert.That(body.RenderingStrategy,
                    Is.EqualTo(snap ? LayerRenderingStrategy.SnapToCardinals : LayerRenderingStrategy.Default));
                Assert.That(CComp<TransformComponent>(uid).LocalRotation, Is.EqualTo(rotation));
                foreach (var layer in sprite.AllLayers.Cast<SpriteComponent.Layer>())
                    _sprite.GetLocalBounds(layer);
                _sprite.GetLocalBounds((uid, sprite));
                _themes.ApplyTheme(NativeEnvironment.Id);
                Assert.That(sprite.GranularLayersRendering, Is.EqualTo(granular));
                foreach (var (layer, strategy) in native)
                    Assert.That(layer.RenderingStrategy, Is.EqualTo(strategy), prototype);
                _sprite.GetLocalBounds((uid, sprite));
            }
            finally
            {
                CEntMan.DeleteEntity(uid);
            }
        });
    }

    [TestCase("ShuttersNormal", true)]
    [TestCase("ShuttersNormal", false)]
    [TestCase("AirlockGlass", true)]
    [TestCase("AirlockGlass", false)]
    [TestCase("DoubleGlassAirlock", true)]
    [TestCase("TripleGlassAirlock", false)]
    public async Task ThemedDoorClipsPlayEveryFrameWithinTheExistingVisualWindow(string prototype, bool opening)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CSpawn(prototype);
            try
            {
                var door = CComp<DoorComponent>(uid);
                var animation = (Animation) (opening ? door.OpeningAnimation : door.ClosingAnimation);
                var tracks = animation.AnimationTracks.ToArray();
                var nativeLength = animation.Length;
                var physical = (door.OpenTimeOne, door.OpenTimeTwo, door.CloseTimeOne, door.CloseTimeTwo);
                var timingFields = (door.OpeningAnimationTime, door.ClosingAnimationTime);
                _themes.ApplyTheme(OldEnvironment.Id);
                var length = animation.Length;
                Assert.That(length, Is.LessThanOrEqualTo(nativeLength));
                if (prototype == "AirlockGlass")
                    Assert.That(length.TotalSeconds, Is.EqualTo(0.6).Within(0.001), "Preserve the old airlock's playback speed.");
                if (prototype == "ShuttersNormal")
                    Assert.That(length, Is.EqualTo(nativeLength), "Do not extend the native shutter visual window.");
                Assert.That(animation.AnimationTracks, Has.Count.EqualTo(tracks.Length));
                Assert.That((door.OpenTimeOne, door.OpenTimeTwo, door.CloseTimeOne, door.CloseTimeTwo), Is.EqualTo(physical));
                Assert.That((door.OpeningAnimationTime, door.ClosingAnimationTime), Is.EqualTo(timingFields));
                SetDoorState(uid, opening ? DoorState.Opening : DoorState.Closing);
                var body = Layer(uid, DoorVisualLayers.Base);
                var stateName = opening ? door.OpeningSpriteState : door.ClosingSpriteState;
                Assert.That(body.State.Name, Is.EqualTo(stateName), "The first frame must be seeded synchronously.");
                Assert.That(body.ActualRsi!.TryGetState(stateName, out var clip), Is.True);
                var frames = new HashSet<int> { body.AnimationFrame };
                var step = (float) length.TotalSeconds * 0.999f / 240f;
                for (var i = 0; i < 240; i++)
                {
                    _animations.FrameUpdate(step);
                    frames.Add(body.AnimationFrame);
                }
                Assert.That(frames, Is.EquivalentTo(Enumerable.Range(0, clip!.DelayCount)), prototype);
                Assert.That(body.AnimationFrame, Is.EqualTo(clip.DelayCount - 1), "Do not cut off the end of the clip.");
                SetDoorState(uid, opening ? DoorState.Open : DoorState.Closed);
                _animations.FrameUpdate(0.02f);
                Assert.That(body.State.Name, Is.EqualTo(opening ? door.OpenSpriteState : door.ClosedSpriteState));
                _themes.ApplyTheme(NativeEnvironment.Id);
                Assert.That(animation.AnimationTracks, Is.EqualTo(tracks), "Restore the original tracks on native presentation.");
                Assert.That(animation.Length, Is.EqualTo(nativeLength));
            }
            finally
            {
                CEntMan.DeleteEntity(uid);
            }
        });
    }

    [TestCase("ShuttersNormal")]
    [TestCase("AirlockGlass")]
    public async Task LiveThemeChangesRetainTheDoorPlaybackClockAndAllowReversal(string prototype)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CSpawn(prototype);
            try
            {
                var door = CComp<DoorComponent>(uid);
                var window = (float) door.OpeningAnimationTime.TotalSeconds;
                SetDoorState(uid, DoorState.Opening);
                _animations.FrameUpdate(window * 0.2f);
                _themes.ApplyTheme(OldEnvironment.Id);
                _animations.FrameUpdate(window * 0.1f);
                var body = Layer(uid, DoorVisualLayers.Base);
                Assert.That(body.ActualRsi!.TryGetState(door.OpeningSpriteState, out var clip), Is.True);
                var expected = prototype == "AirlockGlass" ? 0.24f : 0.405f;
                Assert.That(body.AnimationTime, Is.EqualTo(expected).Within(0.001f));
                _themes.ApplyTheme(NativeEnvironment.Id);
                _animations.FrameUpdate(window * 0.1f);
                Assert.That(body.AnimationTime, Is.EqualTo(window * 0.4f).Within(0.001f));
                _themes.ApplyTheme(OldEnvironment.Id);
                SetDoorState(uid, DoorState.Closing);
                Assert.That(_animations.HasRunningAnimation(uid, DoorComponent.OpenKey), Is.False);
                Assert.That(body.State.Name, Is.EqualTo(door.ClosingSpriteState));
                Assert.That(body.AnimationTime, Is.EqualTo(0f));
                _animations.FrameUpdate((float) ((Animation) door.ClosingAnimation).Length.TotalSeconds * 0.4f);
                Assert.That(body.ActualRsi!.TryGetState(door.ClosingSpriteState, out clip), Is.True);
                Assert.That(body.AnimationTime, Is.EqualTo(clip!.AnimationLength * 0.4f).Within(0.001f));
                SetDoorState(uid, DoorState.Open);
                Assert.That(_animations.HasRunningAnimation(uid, DoorComponent.CloseKey), Is.False);
                Assert.That(body.State.Name, Is.EqualTo(door.OpenSpriteState));
                AssertValidLayers(uid);
            }
            finally
            {
                CEntMan.DeleteEntity(uid);
            }
        });
    }

    [Test]
    public async Task NonTransitionDoorFlicksRetainTheirNativeTracksAndTiming()
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CSpawn("AirlockGlass");
            try
            {
                var door = CComp<DoorComponent>(uid);
                var animations = new[] { (Animation) door.DenyingAnimation, (Animation) door.EmaggingAnimation };
                var originals = animations.Select(animation => (animation.Length, animation.AnimationTracks.ToArray())).ToArray();
                _themes.ApplyTheme(OldEnvironment.Id);
                for (var i = 0; i < animations.Length; i++)
                {
                    Assert.That(animations[i].Length, Is.EqualTo(originals[i].Length));
                    Assert.That(animations[i].AnimationTracks, Is.EqualTo(originals[i].Item2));
                }
                _themes.ApplyTheme(NativeEnvironment.Id);
                for (var i = 0; i < animations.Length; i++)
                {
                    Assert.That(animations[i].Length, Is.EqualTo(originals[i].Length));
                    Assert.That(animations[i].AnimationTracks, Is.EqualTo(originals[i].Item2));
                }
            }
            finally
            {
                CEntMan.DeleteEntity(uid);
            }
        });
    }
}

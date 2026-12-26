#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.RoundIntro;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.RoundIntro;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Antag;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Content.Shared.StatusIcon;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class RoundIntroTest : InteractionTest
{
    private static readonly ProtoId<AntagSpecifierPrototype> WizardSpecifier = "Wizard";

    protected override string PlayerPrototype => "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task RoundStartDeliveryCapsColleaguesIsolatesStationAndSuppressesBriefing()
    {
        var dummies = await Server.AddDummySessions(23);
        var received = new List<RoundIntroEvent>();
        var spawnedEntities = new List<EntityUid>();
        var wasRoundIntro = Server.CfgMan.GetCVar(ArcaneCVars.RoundIntro);
        var wasAltTitles = Server.CfgMan.GetCVar(ArcaneCVars.AlternateJobTitlesEnabled);
        var sound = new SoundPathSpecifier("/Audio/Ambience/Antag/traitor_start.ogg");

        await Client.WaitPost(() =>
        {
            CEntMan.System<RoundIntroSystem>().IntroReceived += received.Add;
        });

        try
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(ArcaneCVars.RoundIntro, true);
                Server.CfgMan.SetCVar(ArcaneCVars.AlternateJobTitlesEnabled, true);

                var minds = SEntMan.System<SharedMindSystem>();
                var meta = SEntMan.System<MetaDataSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);

                var testStation = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(testStation);
                meta.SetEntityName(testStation, "Test Station Omega");
                spawnedEntities.Add(testStation);

                var otherStation = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(otherStation);
                meta.SetEntityName(otherStation, "Foreign Station");
                spawnedEntities.Add(otherStation);

                var viewerProfile = HumanoidCharacterProfile.Random()
                    .WithName("Viewer Crew")
                    .WithGender(Gender.Female)
                    .WithJobAltTitle("CargoTechnician", "CargoTechnicianCourier");
                meta.SetEntityName(SPlayer, "Viewer Crew");
                var viewerMind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(viewerMind, SPlayer, ghostCheckOverride: true);

                SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                    SPlayer, ServerSession, "CargoTechnician", false, false, 1, testStation, viewerProfile));

                // Suppress briefing sound during queued intro delivery through the production entry point.
                SEntMan.System<ServerAntagSelectionSystem>().SendBriefing(ServerSession, string.Empty, null, sound);
                Assert.That(
                    SEntMan.EntityQuery<AudioComponent>().Count(a => a.FileName == sound.Path.ToString()),
                    Is.EqualTo(0));

                // 21 same-department colleagues on testStation, 1 foreign-station, 1 foreign-department.
                for (var i = 0; i < dummies.Length; i++)
                {
                    var session = dummies[i];
                    var mob = SEntMan.SpawnEntity("MobHuman", coords);
                    spawnedEntities.Add(mob);
                    var peerName = i switch
                    {
                        21 => "Foreign Station Peer",
                        22 => "Medical Dept Peer",
                        _ => $"Cargo Peer {i + 1:D2}",
                    };
                    meta.SetEntityName(mob, peerName);
                    Server.PlayerMan.JoinGame(session);
                    Server.PlayerMan.SetAttachedEntity(session, mob);
                    var peerMind = minds.GetOrCreateMind(session.UserId);
                    minds.TransferTo(peerMind, mob, ghostCheckOverride: true);

                    var station = i == 21 ? otherStation : testStation;
                    var job = i == 22 ? "MedicalDoctor" : "CargoTechnician";
                    var peerProfile = HumanoidCharacterProfile.Random().WithName(peerName);
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                        mob, session, job, false, false, i + 2, station, peerProfile));
                }
            });

            await Pair.RunTicksSync(5);

            Assert.That(received, Has.Count.EqualTo(1));
            var ev = received[0];
            Assert.Multiple(() =>
            {
                Assert.That(ev.LateJoin, Is.False);
                Assert.That(ev.Name, Is.EqualTo("Viewer Crew"));
                Assert.That(ev.Station, Is.EqualTo("Test Station Omega"));
                Assert.That(ev.Job, Is.EqualTo(new ProtoId<JobPrototype>("CargoTechnician")));
                Assert.That(ev.AlternateTitle, Is.EqualTo(new ProtoId<JobAlternateTitlePrototype>("CargoTechnicianCourier")));
                Assert.That(ev.TitleGender, Is.EqualTo(Gender.Female));
                Assert.That((ev.RevealSound as SoundPathSpecifier)?.Path, Is.EqualTo(sound.Path));
                Assert.That(ev.Colleagues, Has.Length.EqualTo(20));
                Assert.That(ev.ExtraColleagueCount, Is.EqualTo(1));
                Assert.That(ev.Colleagues.Select(c => c.Name), Does.Not.Contain("Foreign Station Peer"));
                Assert.That(ev.Colleagues.Select(c => c.Name), Does.Not.Contain("Medical Dept Peer"));
                Assert.That(ev.Colleagues.All(c => !string.IsNullOrEmpty(c.Appearance.Species.Id)), Is.True);
            });

            await Client.WaitAssertion(() =>
            {
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                var controller = ui.GetUIController<RoundIntroUIController>();
                Assert.That(controller.IsRevealed, Is.False);
                Assert.That(
                    CEntMan.EntityQuery<AudioComponent>().Count(a => a.FileName == sound.Path.ToString()),
                    Is.EqualTo(0));

                for (var i = 0; i < 20; i++)
                    controller.FrameUpdate(new FrameEventArgs(0.03f));

                Assert.That(controller.IsRevealed, Is.True);
                Assert.That(
                    CEntMan.EntityQuery<AudioComponent>().Count(a => a.FileName == sound.Path.ToString()),
                    Is.EqualTo(1));
            });

            await Server.WaitAssertion(() =>
            {
                Assert.That(
                    SEntMan.EntityQuery<AudioComponent>().Count(a => a.FileName == sound.Path.ToString()),
                    Is.EqualTo(0));

                SEntMan.System<ServerAntagSelectionSystem>().SendBriefing(ServerSession, string.Empty, null, sound);
                Assert.That(
                    SEntMan.EntityQuery<AudioComponent>().Count(a => a.FileName == sound.Path.ToString()),
                    Is.EqualTo(1));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                ui.GetUIController<RoundIntroUIController>().FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 1f));
                CEntMan.System<RoundIntroSystem>().IntroReceived -= received.Add;
            });

            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(ArcaneCVars.RoundIntro, wasRoundIntro);
                Server.CfgMan.SetCVar(ArcaneCVars.AlternateJobTitlesEnabled, wasAltTitles);
                foreach (var ent in spawnedEntities)
                {
                    if (SEntMan.EntityExists(ent))
                        SEntMan.DeleteEntity(ent);
                }
            });
        }
    }

    [Test]
    public async Task PrePlayerSpawnLateJoinAndDisabledCVarContracts()
    {
        var received = new List<RoundIntroEvent>();
        var spawnedEntities = new List<EntityUid>();
        var wasRoundIntro = Server.CfgMan.GetCVar(ArcaneCVars.RoundIntro);
        var nukeopsSound = new SoundPathSpecifier("/Audio/Ambience/Antag/nukeops_start.ogg");

        await Client.WaitPost(() =>
        {
            CEntMan.System<RoundIntroSystem>().IntroReceived += received.Add;
        });

        try
        {
            // 1. PrePlayerSpawn antagonist (Wizard): no station, no job, no colleagues, RevealSound captured.
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(ArcaneCVars.RoundIntro, true);
                var minds = SEntMan.System<SharedMindSystem>();
                var roles = SEntMan.System<SharedRoleSystem>();
                var meta = SEntMan.System<MetaDataSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);

                var wizardMob = SEntMan.SpawnEntity("MobHuman", coords);
                spawnedEntities.Add(wizardMob);
                meta.SetEntityName(wizardMob, "Archmage Test");
                Server.PlayerMan.SetAttachedEntity(ServerSession!, wizardMob);
                var mind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(mind, wizardMob, ghostCheckOverride: true);
                roles.MindAddRole(mind, "MindRoleWizard", silent: true);

                var dummyRule = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                spawnedEntities.Add(dummyRule);
                var antagComp = SEntMan.AddComponent<AntagSelectionComponent>(dummyRule);
                var wizSpec = SProtoMan.Index(WizardSpecifier);

                SEntMan.EventBus.RaiseEvent(EventSource.Local, new RulePlayerSpawningEvent(
                    new List<ICommonSession> { ServerSession },
                    new Dictionary<NetUserId, HumanoidCharacterProfile>(),
                    false));

                var briefing = new AntagBriefingSoundEvent(ServerSession, nukeopsSound);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref briefing);
                Assert.That(briefing.Suppressed, Is.True);

                var afterEv = new AfterAntagEntitySelectedEvent(ServerSession, wizardMob, (dummyRule, antagComp), wizSpec);
                SEntMan.EventBus.RaiseLocalEvent(dummyRule, ref afterEv, true);
            });

            await Pair.RunTicksSync(4);

            Assert.That(received, Has.Count.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(received[0].Name, Is.EqualTo("Archmage Test"));
                Assert.That(received[0].Antagonist, Is.EqualTo(new ProtoId<AntagPrototype>("Wizard")));
                Assert.That(received[0].Job, Is.Null);
                Assert.That(received[0].Station, Is.Null);
                Assert.That(received[0].Colleagues, Is.Empty);
                Assert.That(received[0].ExtraColleagueCount, Is.EqualTo(0));
                Assert.That((received[0].RevealSound as SoundPathSpecifier)?.Path, Is.EqualTo(nukeopsSound.Path));
            });

            // 2. LateJoin spawn: LateJoin = true and empty colleagues.
            await Server.WaitPost(() =>
            {
                var minds = SEntMan.System<SharedMindSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);
                var lateMob = SEntMan.SpawnEntity("MobHuman", coords);
                spawnedEntities.Add(lateMob);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, lateMob);
                var mind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(mind, lateMob, ghostCheckOverride: true);

                var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(station);
                SEntMan.System<MetaDataSystem>().SetEntityName(station, "LateJoin Station");
                spawnedEntities.Add(station);

                var profile = HumanoidCharacterProfile.Random().WithName("Late Joiner");
                SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                    lateMob, ServerSession, "CargoTechnician", true, false, 1, station, profile));
            });

            await Pair.RunTicksSync(4);

            Assert.That(received, Has.Count.EqualTo(2));
            Assert.Multiple(() =>
            {
                Assert.That(received[1].LateJoin, Is.True);
                Assert.That(received[1].Colleagues, Is.Empty);
                Assert.That(received[1].ExtraColleagueCount, Is.EqualTo(0));
                Assert.That(received[1].Station, Is.EqualTo("LateJoin Station"));
            });

            // 3. Disabled CVar emits no intro and does not suppress briefing sound.
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(ArcaneCVars.RoundIntro, false);
                var minds = SEntMan.System<SharedMindSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);
                var thirdMob = SEntMan.SpawnEntity("MobHuman", coords);
                spawnedEntities.Add(thirdMob);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, thirdMob);
                var mind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(mind, thirdMob, ghostCheckOverride: true);

                var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(station);
                spawnedEntities.Add(station);

                SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                    thirdMob, ServerSession, "CargoTechnician", false, false, 1, station, HumanoidCharacterProfile.Random()));

                var disabledBriefing = new AntagBriefingSoundEvent(ServerSession, nukeopsSound);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref disabledBriefing);
                Assert.That(disabledBriefing.Suppressed, Is.False);
            });

            await Pair.RunTicksSync(4);
            Assert.That(received, Has.Count.EqualTo(2));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                ui.GetUIController<RoundIntroUIController>().FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 1f));
                CEntMan.System<RoundIntroSystem>().IntroReceived -= received.Add;
            });

            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(ArcaneCVars.RoundIntro, wasRoundIntro);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, SPlayer);
                foreach (var ent in spawnedEntities)
                {
                    if (SEntMan.EntityExists(ent))
                        SEntMan.DeleteEntity(ent);
                }
            });
        }
    }

    [Test]
    public async Task ClientThemeCardCleanupAndAntiStuckLifecycle()
    {
        await Client.WaitAssertion(() =>
        {
            // Theme assertions
            var crew = RoundIntroTheme.Resolve(null);
            var traitor = RoundIntroTheme.Resolve("Traitor");
            var spy = RoundIntroTheme.Resolve("Spy");
            var thief = RoundIntroTheme.Resolve("Thief");
            var heretic = RoundIntroTheme.Resolve("Heretic");
            var wizard = RoundIntroTheme.Resolve("Wizard");
            var blob = RoundIntroTheme.Resolve("Blob");
            var custom = RoundIntroTheme.Resolve("UnknownCustomAntag");

            Assert.Multiple(() =>
            {
                Assert.That(crew.BeamColor.B, Is.GreaterThan(crew.BeamColor.R).And.GreaterThan(crew.BeamColor.G));
                Assert.That(crew.Figure, Is.Null);
                Assert.That(crew.TitleLocKey, Is.EqualTo("arcane-round-intro-crew"));
                Assert.That(traitor.BeamColor.R, Is.GreaterThan(traitor.BeamColor.G).And.GreaterThan(traitor.BeamColor.B));
                Assert.That(traitor.Figure, Is.Not.Null);
                Assert.That(traitor.TitleLocKey, Is.EqualTo("arcane-round-intro-traitor"));
                Assert.That(spy.BeamColor.R, Is.GreaterThan(spy.BeamColor.G).And.GreaterThan(spy.BeamColor.B));
                Assert.That(spy.Figure, Is.Not.Null);
                Assert.That(spy.TitleLocKey, Is.EqualTo("arcane-round-intro-spy"));
                Assert.That(MathF.Abs(thief.BeamColor.R - thief.BeamColor.B), Is.LessThan(0.20f));
                Assert.That(thief.Figure, Is.Not.Null);
                Assert.That(thief.TitleLocKey, Is.EqualTo("arcane-round-intro-thief"));
                Assert.That(heretic.BeamColor.G, Is.GreaterThan(heretic.BeamColor.R).And.GreaterThan(heretic.BeamColor.B));
                Assert.That(heretic.Figure, Is.Not.Null);
                Assert.That(heretic.TitleLocKey, Is.EqualTo("arcane-round-intro-heretic"));
                Assert.That(wizard.BeamColor.R, Is.GreaterThan(0.45f));
                Assert.That(wizard.BeamColor.B, Is.GreaterThan(0.8f));
                Assert.That(wizard.BeamColor.G, Is.LessThan(0.40f));
                Assert.That(wizard.Figure, Is.Not.Null);
                Assert.That(wizard.TitleLocKey, Is.EqualTo("arcane-round-intro-wizard"));
                Assert.That(blob.BeamColor.R, Is.GreaterThan(0.7f));
                Assert.That(blob.BeamColor.G, Is.GreaterThan(0.6f));
                Assert.That(blob.BeamColor.B, Is.LessThan(0.25f));
                Assert.That(blob.Figure, Is.Not.Null);
                Assert.That(blob.TitleLocKey, Is.EqualTo("arcane-round-intro-blob"));
                Assert.That(custom.BeamColor, Is.Not.EqualTo(crew.BeamColor));
                Assert.That(custom.Figure, Is.Null);
                Assert.That(custom.TitleLocKey, Is.Null);
            });

            // Card presentation, real entity portrait, dummy cleanup, and click containment
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var sprites = CEntMan.System<SpriteSystem>();
            var appearance = new RoundIntroColleagueAppearance(
                HumanoidCharacterProfile.DefaultSpecies,
                Sex.Male,
                HumanoidCharacterAppearance.DefaultWithSpecies(HumanoidCharacterProfile.DefaultSpecies, Sex.Male),
                1f,
                new());

            var cardData = new RoundIntroEvent(
                CEntMan.GetNetEntity(CPlayer),
                "Test Subject",
                "StationAi",
                null,
                null,
                "Traitor",
                "Station Alpha",
                false,
                null,
                [
                    new RoundIntroColleague("Peer A", "CargoTechnician", appearance),
                    new RoundIntroColleague("Peer B", "CargoTechnician", appearance),
                    new RoundIntroColleague("Peer C", "CargoTechnician", appearance),
                ],
                0);

            var card = new RoundIntroCard();
            var skipClicks = 0;
            card.SkipRequested += () => skipClicks++;
            ui.RootControl.AddChild(card);

            try
            {
                card.ShowPreviewIdentity("Preview Name", null);
                Assert.Multiple(() =>
                {
                    Assert.That(card.IsTitleVisible, Is.False);
                    Assert.That(card.CurrentTitleText, Is.Empty);
                });

                card.ApplyRoleData(cardData, CProtoMan, sprites);
                Assert.Multiple(() =>
                {
                    Assert.That(card.IsTitleVisible, Is.False);
                    Assert.That(card.CurrentTitleText, Is.Empty);
                    Assert.That(card.HasAntagFigure, Is.False);
                    Assert.That(card.AntagFigureEntity, Is.Not.Null);
                    Assert.That(card.ColleagueDummies, Has.Count.EqualTo(3));
                });

                card.SetPortrait(CPlayer);
                Assert.That(card.PortraitEntity, Is.EqualTo(CPlayer));

                card.TriggerReveal();
                Assert.Multiple(() =>
                {
                    Assert.That(card.IsTitleVisible, Is.True);
                    Assert.That(card.CurrentTitleText, Is.EqualTo(Loc.GetString("arcane-round-intro-traitor").ToUpperInvariant()));
                    Assert.That(card.HasAntagFigure, Is.True);
                });

                var clickHandled = card.DispatchTestKeyBindDown(new GUIBoundKeyEventArgs(
                    EngineKeyFunctions.UIClick,
                    BoundKeyState.Down,
                    ScreenCoordinates.Invalid,
                    true,
                    Vector2.Zero,
                    Vector2.Zero));
                Assert.That(clickHandled, Is.True);
                Assert.That(skipClicks, Is.EqualTo(1));

                var figEnt = card.AntagFigureEntity;
                var spawnedDummies = card.ColleagueDummies.ToArray();
                card.DisposeResources();
                Assert.That(figEnt != null && !CEntMan.EntityExists(figEnt.Value), Is.True);
                Assert.That(spawnedDummies.All(d => !CEntMan.EntityExists(d)), Is.True);
            }
            finally
            {
                card.DisposeResources();
                card.Orphan();
            }

            // UIController + ScalingViewport anti-stuck & ReducedMotion checks
            var controller = ui.GetUIController<RoundIntroUIController>();
            var viewport = ui.ActiveScreen?.GetWidget<MainViewport>()?.Viewport;
            Assert.That(viewport, Is.Not.Null);

            var wasReduced = Client.CfgMan.GetCVar(CCVars.ReducedMotion);
            try
            {
                Client.CfgMan.SetCVar(CCVars.ReducedMotion, false);
                var playerNet = CEntMan.GetNetEntity(CPlayer);
                var firstIntro = new RoundIntroEvent(playerNet, "Test Subject", "CargoTechnician", null, null, null, "Station Alpha", true, null, [], 0);

                CEntMan.EventBus.RaiseEvent(EventSource.Network, firstIntro);
                Assert.That(controller.IsIntroActive, Is.True);
                var originalCard = ui.RootControl.Children.OfType<RoundIntroCard>().Single();
                CEntMan.EventBus.RaiseEvent(EventSource.Network, firstIntro);
                Assert.That(ui.RootControl.Children.OfType<RoundIntroCard>().Single(), Is.SameAs(originalCard));
                Assert.That(viewport!.RenderPaused, Is.False);
                controller.FrameUpdate(new FrameEventArgs(RoundIntroUIController.AbruptFadeDuration + 0.05f));
                Assert.That(viewport.RenderPaused, Is.True);

                // Skip before 0.65s reveal beat
                var activeCard = ui.RootControl.Children.OfType<RoundIntroCard>().Single();
                activeCard.DispatchTestKeyBindDown(new GUIBoundKeyEventArgs(
                    EngineKeyFunctions.UIClick, BoundKeyState.Down, ScreenCoordinates.Invalid, true, Vector2.Zero, Vector2.Zero));
                Assert.That(controller.IsRevealed, Is.False);

                controller.FrameUpdate(new FrameEventArgs(0.016f));
                Assert.That(viewport.RenderPaused, Is.False);
                for (var i = 0; i < 8; i++)
                    controller.FrameUpdate(new FrameEventArgs(0.3f));

                Assert.That(controller.IsIntroActive, Is.False);
                Assert.That(viewport.RenderPaused, Is.False);

                // Duplicate event for the already dismissed entity must be ignored.
                CEntMan.EventBus.RaiseEvent(EventSource.Network, firstIntro);
                Assert.That(controller.IsIntroActive, Is.False);

                // Hard 10s anti-stuck timeout restores viewport rendering.
                var secondNet = new NetEntity(playerNet.Id + 100000);
                var stuckIntro = new RoundIntroEvent(secondNet, "Stuck Subject", null, null, null, null, null, true, null, [], 0);
                CEntMan.EventBus.RaiseEvent(EventSource.Network, stuckIntro);
                Assert.That(controller.IsIntroActive, Is.True);
                Assert.That(viewport.RenderPaused, Is.False);
                controller.FrameUpdate(new FrameEventArgs(RoundIntroUIController.AbruptFadeDuration + 0.05f));
                Assert.That(viewport.RenderPaused, Is.True);
                controller.FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 0.5f));
                Assert.That(controller.IsIntroActive, Is.False);
                Assert.That(viewport.RenderPaused, Is.False);

                // Antagonist reveal sound delays reveal beat cleanly to AntagRevealBeatDelay (0.50s)
                var antagSound = new SoundPathSpecifier("/Audio/Ambience/Antag/traitor_start.ogg");
                var delayedNet = new NetEntity(playerNet.Id + 99999);
                var delayedIntro = new RoundIntroEvent(delayedNet, "Delayed Antag", "MedicalDoctor", null, null, "Traitor", "Station Alpha", true, antagSound, [], 0);
                CEntMan.EventBus.RaiseEvent(EventSource.Network, delayedIntro);
                for (var i = 0; i < 12; i++)
                    controller.FrameUpdate(new FrameEventArgs(0.03f));
                Assert.That(controller.IsRevealed, Is.False);
                for (var i = 0; i < 8; i++)
                    controller.FrameUpdate(new FrameEventArgs(0.03f));
                Assert.That(controller.IsRevealed, Is.True);
                controller.FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 1f));
                Assert.That(controller.IsIntroActive, Is.False);
                Assert.That(viewport.RenderPaused, Is.False);

                // ReducedMotion closes immediately on skip without exit fade frames.
                Client.CfgMan.SetCVar(CCVars.ReducedMotion, true);
                var thirdNet = new NetEntity(playerNet.Id + 100001);
                var reducedIntro = new RoundIntroEvent(thirdNet, "Reduced Subject", null, null, null, null, null, true, null, [], 0);
                CEntMan.EventBus.RaiseEvent(EventSource.Network, reducedIntro);
                Assert.That(controller.IsIntroActive, Is.True);
                var reducedCard = ui.RootControl.Children.OfType<RoundIntroCard>().Single();
                reducedCard.DispatchTestKeyBindDown(new GUIBoundKeyEventArgs(
                    EngineKeyFunctions.UIClick, BoundKeyState.Down, ScreenCoordinates.Invalid, true, Vector2.Zero, Vector2.Zero));
                Assert.That(controller.IsIntroActive, Is.False);
                Assert.That(viewport.RenderPaused, Is.False);
            }
            finally
            {
                Client.CfgMan.SetCVar(CCVars.ReducedMotion, wasReduced);
                controller.FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 1f));
            }
        });
    }
}

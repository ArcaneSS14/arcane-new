using System.Linq;
using Content.Arcane.Server.CorticalBorer;
using Content.Arcane.Server.CorticalBorer.Objectives;
using Content.Arcane.Shared.CorticalBorer;
using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Arcane.Shared.Ghost;
using Content.Client.StatusIcon;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.Helpers;
using Content.Medical.Common.Body;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Medical.Components;
using Content.Server.Objectives;
using Content.Server.Objectives.Components;
using Content.Server.Polymorph.Systems;
using Content.Server.Resist;
using Content.Server.Station.Systems;
using Content.Server.StationEvents;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Body;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.MedicalScanner;
using Content.Shared.Mind;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Polymorph;
using Content.Shared.Roles;
using Content.Shared.Speech;
using Content.Shared.Station.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Content.Trauma.Common.Medical.HealthAnalyzer;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class CorticalBorerLifecycleTest : GameTest
{
    private static readonly ProtoId<JobPrototype> Captain = "Captain";
    private static readonly ProtoId<JobPrototype> Chemist = "Chemist";
    private static readonly ProtoId<OrganCategoryPrototype> Brain = "Brain";

    [Test]
    public async Task DispenserRequiresCurrentHostAndOwnerAndAvoidsUpdatesAtCap()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            var host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var ui = Server.System<SharedUserInterfaceSystem>();
            var key = CorticalBorerDispenserUiKey.Key;

            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key), Is.False);
            Assert.That(system.InfestTarget((worm, borer), host), Is.True);
            ui.OpenUi(worm, key, host);
            Assert.That(ui.IsUiOpen(worm, key, host), Is.False);
            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.True);
            Assert.That(ui.TryGetUiState<CorticalBorerDispenserBoundUserInterfaceState>(worm, key, out _), Is.True);

            var amount = borer.InjectAmount;
            var changedAmount = amount == 1 ? 5 : 1;
            ui.RaiseUiMessage(worm, key, new CorticalBorerDispenserSetInjectAmountMessage(changedAmount) { Actor = host });
            Assert.That(borer.InjectAmount, Is.EqualTo(amount));
            ui.OpenUi(worm, HealthAnalyzerUiKey.Key, worm);
            ui.RaiseUiMessage(worm, HealthAnalyzerUiKey.Key,
                new CorticalBorerDispenserSetInjectAmountMessage(changedAmount) { Actor = worm });
            Assert.That(borer.InjectAmount, Is.EqualTo(amount));
            ui.RaiseUiMessage(worm, key, new CorticalBorerDispenserSetInjectAmountMessage(changedAmount) { Actor = worm });
            Assert.That(borer.InjectAmount, Is.EqualTo(changedAmount));

            system.UpdateChemicals((worm, borer), borer.ChemicalPointCap);
            Assert.That(borer.ChemicalPoints, Is.EqualTo(borer.ChemicalPointCap));
            Assert.That(ui.TryGetUiState<CorticalBorerDispenserBoundUserInterfaceState>(worm, key, out var cappedState), Is.True);
            system.UpdateChemicals((worm, borer), borer.ChemicalGenerationRate);
            Assert.That(ui.TryGetUiState<CorticalBorerDispenserBoundUserInterfaceState>(worm, key, out var unchangedState), Is.True);
            Assert.That(unchangedState, Is.SameAs(cappedState));

            system.UpdateChemicals((worm, borer), -1);
            Assert.That(ui.TryGetUiState<CorticalBorerDispenserBoundUserInterfaceState>(worm, key, out var spentState), Is.True);
            Assert.That(spentState, Is.Not.SameAs(cappedState));

            var chemical = SProtoMan.Index(new ProtoId<CorticalBorerChemicalPrototype>("borerBicaridine"));
            var inject = new CorticalBorerDispenserInjectMessage(chemical.Reagent) { Actor = worm };
            var points = borer.ChemicalPoints;
            ui.RaiseUiMessage(worm, key, inject);
            Assert.That(borer.ChemicalPoints, Is.EqualTo(points - chemical.Cost * changedAmount));

            var minds = Server.System<SharedMindSystem>();
            var wormMind = minds.CreateMind(null);
            minds.TransferTo(wormMind, worm, mind: wormMind.Comp);
            var infestation = SComp<CorticalBorerInfestedComponent>(host);
            system.TakeControlHost((worm, borer), infestation);
            Assert.That(borer.ControllingHost, Is.True);
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.False);
            system.EndControl((host, infestation));
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.False);

            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.True);
            var statusEffects = Server.System<StatusEffectsSystem>();
            Assert.That(statusEffects.TrySetStatusEffectDuration(host, "CorticalBorerProtection", out var protection), Is.True);
            points = borer.ChemicalPoints;
            ui.RaiseUiMessage(worm, key, new CorticalBorerDispenserInjectMessage(chemical.Reagent) { Actor = worm });
            Assert.That(borer.ChemicalPoints, Is.EqualTo(points));
            ui.CloseUi(worm, key, worm);
            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.False);

            SEntMan.DeleteEntity(protection!.Value);
            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.True);
            Assert.That(system.TryEjectBorer((worm, borer)), Is.True);
            Assert.That(ui.IsUiOpen(worm, key), Is.False);
        });
    }

    [Test]
    public async Task InfestationAndEjectionRestoreSpeechAndPressureState()
    {
        var map = await Pair.CreateTestMap();
        EntityUid worm = default, host = default;
        await Server.WaitAssertion(() =>
        {
            worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.False);
            Assert.That(SComp<BarotraumaComponent>(worm).HasImmunity, Is.False);
            system.InfestTarget((worm, borer), host);
            Assert.That(borer.Host, Is.EqualTo(host));
            Assert.That(SComp<CorticalBorerInfestedComponent>(host).InfestationContainer.Contains(worm), Is.True);
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.True);
            Assert.That(SComp<BarotraumaComponent>(worm).HasImmunity, Is.True);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.False);
            Assert.That(system.TryEjectBorer((worm, borer)), Is.True);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<CorticalBorerComponent>(worm).Host, Is.Null);
            Assert.That(SHasComp<CorticalBorerInfestedComponent>(host), Is.False);
            Assert.That(Server.System<StatusEffectsSystem>().HasStatusEffect(worm, "StatusEffectPressureImmunityCorticalBorer"), Is.False);
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.False);
            Assert.That(SComp<BarotraumaComponent>(worm).HasImmunity, Is.False);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task DeletingHostEjectsBorerAndPreservesBorerMind(bool controlling)
    {
        var map = await Pair.CreateTestMap();
        EntityUid worm = default;
        await Server.WaitAssertion(() =>
        {
            worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            var host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var minds = Server.System<SharedMindSystem>();
            var wormMind = minds.CreateMind(null);
            var hostMind = minds.CreateMind(null);
            minds.TransferTo(wormMind, worm, mind: wormMind);
            minds.TransferTo(hostMind, host, mind: hostMind);
            system.InfestTarget((worm, borer), host);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.False);

            EntityUid? holder = null;
            if (controlling)
            {
                system.TakeControlHost((worm, borer), SComp<CorticalBorerInfestedComponent>(host));
                Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(host));
                holder = hostMind.Comp.OwnedEntity;
                Assert.That(holder, Is.Not.Null.And.Not.EqualTo(host));
            }

            SEntMan.DeleteEntity(host);

            Assert.That(SEntMan.Deleted(worm), Is.False);
            Assert.That(borer.Host, Is.Null);
            Assert.That(borer.ControllingHost, Is.False);
            Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(worm));
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.False);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
            Assert.That(SComp<TransformComponent>(worm).ParentUid, Is.Not.EqualTo(host));
            if (controlling)
            {
                Assert.That(hostMind.Comp.OwnedEntity, Is.Not.EqualTo(host));
                Assert.That(hostMind.Comp.OwnedEntity, Is.Not.EqualTo(holder));
            }
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BarotraumaComponent>(worm).HasImmunity, Is.False);
            Assert.That(Server.System<StatusEffectsSystem>().HasStatusEffect(worm, "StatusEffectPressureImmunityCorticalBorer"), Is.False);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ForceSpeechWindowCannotReopenWithoutTheAction(bool eject)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            var host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var actions = Server.System<SharedActionsSystem>();
            var ui = Server.System<SharedUserInterfaceSystem>();
            var key = CorticalBorerForceSpeakUiKey.Key;
            system.InfestTarget((worm, borer), host);
            Assert.That(actions.TryGetActionById(worm, "ActionBorerForceSpeakHost", out var action), Is.True);

            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key), Is.False, "A raw open must not arm the ability.");

            Assert.That(actions.PerformAction(worm, action!.Value), Is.True);
            Assert.That(action.Value.Comp.Toggled, Is.True);
            Assert.That(action.Value.Comp.Cooldown, Is.Not.Null);
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.True);
            ui.OpenUi(worm, key, host);
            Assert.That(ui.IsUiOpen(worm, key, host), Is.False, "Only the borer may use its ability UI.");

            if (eject)
                Assert.That(system.TryEjectBorer((worm, borer)), Is.True);
            else
                ui.RaiseUiMessage(worm, key, new CorticalBorerForceSpeakMessage("Hello") { Actor = worm });
            Assert.That(ui.IsUiOpen(worm, key), Is.False);
            Assert.That(action.Value.Comp.Toggled, Is.False);
            ui.RaiseUiMessage(worm, key, new CorticalBorerForceSpeakMessage("Repeated") { Actor = worm });
            ui.OpenUi(worm, key, worm);
            Assert.That(ui.IsUiOpen(worm, key), Is.False, "Closing consumes this activation even while the cooldown is active.");
        });
    }

    private static PoolSettings ForceSpeechPair => new() { Connected = true, Fresh = true, Destructive = true };

    [Test]
    [PairConfig(nameof(ForceSpeechPair))]
    public async Task ForceSpeechConsumesAuthorChatBudget()
    {
        await OverrideCVar(Side.Server, CCVars.ChatRateLimitCount, 1);
        await OverrideCVar(Side.Server, CCVars.ChatRateLimitPeriod, 60f);
        await OverrideCVar(Side.Server, CCVars.ChatRateLimitAnnounceAdminsDelay, -1);

        var map = await Pair.CreateTestMap();
        var session = ServerSession!;
        var previousAttachment = session.AttachedEntity;
        Entity<MindComponent>? borerMind = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
                var host = SSpawnAtPosition("MobHuman", map.GridCoords);
                var system = Server.System<CorticalBorerSystem>();
                var minds = Server.System<SharedMindSystem>();
                borerMind = minds.CreateMind(session.UserId);
                minds.TransferTo(borerMind.Value, worm, mind: borerMind.Value.Comp);
                Assert.That(session.AttachedEntity, Is.EqualTo(worm));
                Assert.That(system.InfestTarget(SEntity<CorticalBorerComponent>(worm), host), Is.True);

                var listener = SEntMan.AddComponent<TestListenerComponent>(host);
                var actions = Server.System<SharedActionsSystem>();
                var ui = Server.System<SharedUserInterfaceSystem>();
                var key = CorticalBorerForceSpeakUiKey.Key;
                Assert.That(actions.TryGetActionById(worm, "ActionBorerForceSpeakHost", out var action), Is.True);

                Speak("Hello");
                Assert.That(listener.Events.GetValueOrDefault(typeof(EntitySpokeEvent))?.Count, Is.EqualTo(1));

                // Isolate the shared chat budget from the ability's independent cooldown.
                actions.RemoveCooldown(action!.Value);
                Speak("Repeated");
                Assert.That(listener.Events.GetValueOrDefault(typeof(EntitySpokeEvent))?.Count, Is.EqualTo(1));

                void Speak(string message)
                {
                    Assert.That(actions.PerformAction(worm, action!.Value), Is.True);
                    Assert.That(ui.IsUiOpen(worm, key, worm), Is.True);
                    ui.RaiseUiMessage(worm, key, new CorticalBorerForceSpeakMessage(message) { Actor = worm });
                    Assert.That(ui.IsUiOpen(worm, key, worm), Is.False);
                }
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (borerMind is { } mind)
                    Server.System<SharedMindSystem>().WipeMind(mind);

                Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
            });
        }
    }

    [Test]
    public async Task CheckBloodUsesNativeScanAndClearsItOnExit()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            var host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var actions = Server.System<SharedActionsSystem>();
            var ui = Server.System<SharedUserInterfaceSystem>();
            var key = HealthAnalyzerUiKey.Key;
            system.InfestTarget((worm, borer), host);

            Assert.That(actions.TryGetActionById(worm, "ActionBorerCheckBlood", out var action), Is.True);
            Assert.That(actions.PerformAction(worm, action!.Value), Is.True);
            var scanner = SComp<HealthAnalyzerComponent>(worm);
            Assert.That(scanner.ScannedEntity, Is.EqualTo(host));
            Assert.That(ui.IsUiOpen(worm, key, worm), Is.True);
            ui.OpenUi(worm, key, host);
            Assert.That(ui.IsUiOpen(worm, key, host), Is.False);

            var brain = Server.System<BodySystem>().GetOrgan(host, Brain);
            Assert.That(brain, Is.Not.Null);
            ui.RaiseUiMessage(worm, key, new HealthAnalyzerPartMessage(Brain) { Actor = worm });
            Assert.That(scanner.CurrentBodyPart, Is.EqualTo(brain), "The native part handler must work inside the host.");
            ui.CloseUi(worm, key, worm);
            AssertCleared();

            Assert.That(system.TryToggleCheckBlood((worm, borer)), Is.True);
            Assert.That(scanner.ScannedEntity, Is.EqualTo(host));
            Assert.That(scanner.CurrentBodyPart, Is.Null);
            ui.RaiseUiMessage(worm, key, new HealthAnalyzerPartMessage(Brain) { Actor = worm });
            Assert.That(scanner.CurrentBodyPart, Is.EqualTo(brain));
            Assert.That(system.TryEjectBorer((worm, borer)), Is.True);
            AssertCleared();
            ui.RaiseUiMessage(worm, key, new HealthAnalyzerPartMessage(Brain) { Actor = worm });
            AssertCleared();

            void AssertCleared()
            {
                Assert.That(ui.IsUiOpen(worm, key), Is.False);
                Assert.That(scanner.ScannedEntity, Is.Null);
                Assert.That(scanner.CurrentBodyPart, Is.Null);
                Assert.That(scanner.LastHandheldScan, Is.Null);
            }
        });
    }

    [Test]
    public async Task ObsoleteWillingHostRequestsCannotChangeConsent()
    {
        var map = await Pair.CreateTestMap();
        var session = ServerSession!;
        var previousAttachment = session.AttachedEntity;
        EntityUid worm = default, host = default;
        Entity<MindComponent>? hostMind = null;
        CorticalBorerWillingHostEui first = null, beforeEject = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
                host = SSpawnAtPosition("MobHuman", map.GridCoords);
                var borer = SComp<CorticalBorerComponent>(worm);
                var system = Server.System<CorticalBorerSystem>();
                var minds = Server.System<SharedMindSystem>();
                Assert.That(system.InfestTarget((worm, borer), host), Is.True);
                var actions = Server.System<SharedActionsSystem>();
                Assert.That(actions.TryGetActionById(worm, "ActionBorerWillingHost", out var willingAction), Is.True);
                Assert.That(actions.PerformAction(worm, willingAction!.Value), Is.False);
                Assert.That(willingAction.Value.Comp.Cooldown, Is.Null);

                hostMind = minds.CreateMind(session.UserId);
                minds.TransferTo(hostMind.Value, host, mind: hostMind.Value.Comp);
                Assert.That(session.AttachedEntity, Is.EqualTo(host));
                Assert.That(actions.PerformAction(worm, willingAction.Value), Is.True);
                Assert.That(willingAction.Value.Comp.Cooldown, Is.Not.Null);

                first = system.AskForWillingHost((worm, borer));
                var beforeMindChange = system.AskForWillingHost((worm, borer));
                Assert.That(first, Is.Not.Null);
                Assert.That(beforeMindChange, Is.Not.Null);
                Assert.That(first!.IsShutDown, Is.True);
                first!.HandleMessage(new CorticalBorerWillingHostChoiceMessage(true));
                Assert.That(system.IsWillingHost((worm, borer), host), Is.False);

                var other = SSpawnAtPosition("MobHuman", map.GridCoords);
                minds.TransferTo(hostMind.Value, other, mind: hostMind.Value.Comp);
                Assert.That(beforeMindChange!.IsShutDown, Is.True);
                minds.TransferTo(hostMind.Value, host, mind: hostMind.Value.Comp);
                beforeMindChange!.HandleMessage(new CorticalBorerWillingHostChoiceMessage(true));
                Assert.That(system.IsWillingHost((worm, borer), host), Is.False);

                beforeEject = system.AskForWillingHost((worm, borer));
                Assert.That(beforeEject, Is.Not.Null);
                Assert.That(system.TryEjectBorer((worm, borer)), Is.True);
                Assert.That(beforeEject!.IsShutDown, Is.True);
            });

            // Ejection removes the infested component deferred; reinfest the same host after culling.
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                var borer = SComp<CorticalBorerComponent>(worm);
                var system = Server.System<CorticalBorerSystem>();
                system.InfestTarget((worm, borer), host);

                beforeEject!.HandleMessage(new CorticalBorerWillingHostChoiceMessage(true));
                Assert.That(system.IsWillingHost((worm, borer), host), Is.False);

                var current = system.AskForWillingHost((worm, borer));
                Assert.That(current, Is.Not.Null);
                current!.HandleMessage(new CorticalBorerWillingHostChoiceMessage(true));
                Assert.That(system.IsWillingHost((worm, borer), host), Is.True);
                Assert.That(current!.IsShutDown, Is.True);

                first!.HandleMessage(new CorticalBorerWillingHostChoiceMessage(false));
                beforeEject!.HandleMessage(new CorticalBorerWillingHostChoiceMessage(false));
                Assert.That(system.IsWillingHost((worm, borer), host), Is.True);

                var minds = Server.System<SharedMindSystem>();
                var wormMind = minds.CreateMind(null);
                minds.TransferTo(wormMind, worm, mind: wormMind);
                var infestation = SComp<CorticalBorerInfestedComponent>(host);
                system.TakeControlHost((worm, borer), infestation);
                Assert.That(system.IsWillingHost((worm, borer), host), Is.True);
                Assert.That(infestation.ControlTimeEnd, Is.Null);
                system.EndControl((host, infestation));

                var otherBody = SSpawnAtPosition("MobHuman", map.GridCoords);
                minds.TransferTo(hostMind!.Value, otherBody, mind: hostMind.Value.Comp);
                var replacement = minds.CreateMind(null);
                minds.TransferTo(replacement, host, mind: replacement);
                Assert.That(system.IsWillingHost((worm, borer), host), Is.False);
                system.TakeControlHost((worm, borer), infestation);
                Assert.That(infestation.ControlTimeEnd, Is.Not.Null);
                system.EndControl((host, infestation));

                minds.TransferTo(replacement, null, createGhost: false, mind: replacement);
                minds.TransferTo(hostMind.Value, host, mind: hostMind.Value.Comp);
                Assert.That(system.IsWillingHost((worm, borer), host), Is.True);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (hostMind is { } mind)
                    Server.System<SharedMindSystem>().WipeMind(mind);

                Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
            });
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FailedEjectionAndExternalHolderRemovalPreserveMinds(bool deleteHolder)
    {
        var map = await Pair.CreateTestMap();
        EntityUid worm = default, host = default;
        Entity<MindComponent> wormMind = default, hostMind = default;
        await Server.WaitAssertion(() =>
        {
            worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var minds = Server.System<SharedMindSystem>();
            wormMind = minds.CreateMind(null);
            hostMind = minds.CreateMind(null);
            minds.TransferTo(wormMind, worm, mind: wormMind);
            minds.TransferTo(hostMind, host, mind: hostMind);
            system.InfestTarget((worm, borer), host);
            var infested = SComp<CorticalBorerInfestedComponent>(host);
            system.TakeControlHost((worm, borer), infested);

            // The deferred mind-removal callback must not undo an already returned controller.
            var other = SSpawnAtPosition("MobHuman", map.GridCoords);
            minds.TransferTo(wormMind, other, mind: wormMind);
            minds.TransferTo(wormMind, host, mind: wormMind);
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var infested = SComp<CorticalBorerInfestedComponent>(host);
            Assert.That(borer.ControllingHost, Is.True);
            Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(host));
            var holder = hostMind.Comp.OwnedEntity!.Value;
            Assert.That(infested.ControlContainer.Contains(holder), Is.True);

            SEntMan.EnsureComponent<UnremoveableComponent>(worm).DeleteOnDrop = false;
            Assert.That(system.TryEjectBorer((worm, borer)), Is.False);
            Assert.That(borer.Host, Is.EqualTo(host));
            Assert.That(borer.ControllingHost, Is.True);
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.True);
            Assert.That(SComp<BarotraumaComponent>(worm).HasImmunity, Is.True);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.False);
            Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(host));
            Assert.That(hostMind.Comp.OwnedEntity, Is.EqualTo(holder));

            var containers = Server.System<SharedContainerSystem>();
            if (deleteHolder)
                SEntMan.DeleteEntity(holder);
            else
                Assert.That(containers.Remove(holder, infested.ControlContainer, force: true), Is.True);

            Assert.That(borer.Host, Is.Null);
            Assert.That(borer.ControllingHost, Is.False);
            Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(worm));
            if (deleteHolder)
            {
                Assert.That(SEntMan.Deleted(holder), Is.True);
                Assert.That(hostMind.Comp.OwnedEntity, Is.Not.EqualTo(holder));
                Assert.That(hostMind.Comp.OwnedEntity, Is.Not.EqualTo(host));
            }
            else
                Assert.That(hostMind.Comp.OwnedEntity, Is.EqualTo(host));
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.False);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task ExternalInfestationRemovalCleansUp(int path)
    {
        var map = await Pair.CreateTestMap();
        EntityUid worm = default, host = default;
        await Server.WaitAssertion(() =>
        {
            worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            system.InfestTarget((worm, borer), host);
            Assert.That(system.TryToggleCheckBlood((worm, borer)), Is.True);

            if (path == 0)
                Assert.That(Server.System<SharedContainerSystem>().Remove(worm,
                    SComp<CorticalBorerInfestedComponent>(host).InfestationContainer, force: true), Is.True);
            else if (path == 1)
                SEntMan.RemoveComponent<CorticalBorerInfestedComponent>(host);
            else
                SEntMan.RemoveComponent<CorticalBorerComponent>(worm);

            Assert.That(borer.Host, Is.Null);
            Assert.That(SComp<SpeechComponent>(worm).Enabled, Is.False);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
            Assert.That(SComp<HealthAnalyzerComponent>(worm).ScannedEntity, Is.Null);
            Assert.That(Server.System<SharedUserInterfaceSystem>().IsUiOpen(worm, HealthAnalyzerUiKey.Key), Is.False);
            Assert.That(SComp<TransformComponent>(worm).ParentUid, Is.Not.EqualTo(host));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<CorticalBorerInfestedComponent>(host), Is.False);
            Assert.That(SComp<BarotraumaComponent>(worm).HasImmunity, Is.False);
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PolymorphAndRevertTransferTheOriginalHostMind(bool deleteForm)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var worm = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            var host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borer = SComp<CorticalBorerComponent>(worm);
            var system = Server.System<CorticalBorerSystem>();
            var minds = Server.System<SharedMindSystem>();
            var poly = Server.System<PolymorphSystem>();
            var wormMind = minds.CreateMind(null);
            var hostMind = minds.CreateMind(null);
            minds.TransferTo(wormMind, worm, mind: wormMind);
            minds.TransferTo(hostMind, host, mind: hostMind);
            system.InfestTarget((worm, borer), host);
            system.TakeControlHost((worm, borer), SComp<CorticalBorerInfestedComponent>(host));

            var form = poly.PolymorphEntity(host, new PolymorphConfiguration
            {
                Entity = "MobHuman",
                Forced = true,
                TransferDamage = false,
                RevertOnDelete = true,
                Delay = 0,
            });
            Assert.That(form, Is.Not.Null);
            Assert.That(borer.Host, Is.Null);
            Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(worm));
            Assert.That(hostMind.Comp.OwnedEntity, Is.EqualTo(form));
            system.InfestTarget((worm, borer), form!.Value);
            system.TakeControlHost((worm, borer), SComp<CorticalBorerInfestedComponent>(form.Value));

            if (deleteForm)
                SEntMan.DeleteEntity(form.Value);
            else
                Assert.That(poly.RevertPolymorph(form.Value), Is.EqualTo(host));

            Assert.That(SEntMan.Deleted(worm), Is.False);
            Assert.That(borer.Host, Is.Null);
            Assert.That(wormMind.Comp.OwnedEntity, Is.EqualTo(worm));
            Assert.That(hostMind.Comp.OwnedEntity, Is.EqualTo(host));
            Assert.That(SHasComp<CanEscapeInventoryComponent>(worm), Is.True);
        });
    }

    [Test]
    public async Task RoundEndUsesMindObjectivesWithoutAnActiveInfestation()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var egg = SSpawnAtPosition("CorticalBorerEgg", map.GridCoords);
            var eggSpawner = SComp<GhostRoleMobSpawnerComponent>(egg);
            var worm = SSpawnAtPosition(eggSpawner.Prototype!.Value.Id, map.GridCoords);
            var minds = Server.System<SharedMindSystem>();
            var roles = Server.System<SharedRoleSystem>();
            var mind = minds.CreateMind(null, "EggReportBorer");
            minds.TransferTo(mind, worm, mind: mind.Comp);
            roles.MindAddRoles(mind.Owner, SComp<GhostRoleComponent>(egg).MindRoles, mind.Comp);

            var other = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            var otherMind = minds.CreateMind(null, "OtherReportBorer");
            minds.TransferTo(otherMind, other, mind: otherMind.Comp);
            roles.MindAddRoles(otherMind.Owner, SComp<GhostRoleComponent>(other).MindRoles, otherMind.Comp);

            var unclaimed = SSpawnAtPosition("MobCorticalBorer", map.GridCoords);
            Server.System<MetaDataSystem>().SetEntityName(unclaimed, "UnclaimedReportBorer");
            var borer = SComp<CorticalBorerComponent>(worm);
            var host = SSpawnAtPosition("MobHuman", map.GridCoords);
            var borerSystem = Server.System<CorticalBorerSystem>();
            borerSystem.InfestTarget((worm, borer), host);

            Assert.That(roles.MindHasRole<CorticalBorerRoleComponent>(mind, out var role), Is.True);
            role!.Value.Comp2.WillingHosts.Add(host);
            borerSystem.UpdateChemicals((worm, borer), borer.EggCost);
            var actions = Server.System<SharedActionsSystem>();
            Assert.That(actions.TryGetActionById(worm, "ActionBorerLayEggHost", out var layEgg), Is.True);
            Assert.That(actions.PerformAction(worm, layEgg!.Value), Is.True);
            Assert.That(role.Value.Comp2.EggsLaid, Is.EqualTo(1));

            var objectives = Server.System<ObjectivesSystem>();
            var willing = mind.Comp.Objectives.Single(uid => SHasComp<CorticalBorerWillingHostsConditionComponent>(uid));
            var eggs = mind.Comp.Objectives.Single(uid => SHasComp<CorticalBorerEggsLaidConditionComponent>(uid));
            var survive = mind.Comp.Objectives.Single(uid => SHasComp<SurviveConditionComponent>(uid));
            var willingProgress = objectives.GetProgress(willing, mind);
            var eggProgress = objectives.GetProgress(eggs, mind);
            Assert.That(willingProgress, Is.EqualTo(MathF.Min(1f, 1f / SComp<CorticalBorerWillingHostsConditionComponent>(willing).Target)));
            Assert.That(eggProgress, Is.EqualTo(MathF.Min(1f, 1f / SComp<CorticalBorerEggsLaidConditionComponent>(eggs).Target)));
            Assert.That(objectives.GetProgress(survive, mind), Is.EqualTo(1f));
            AssertReportOnce();

            var station = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<StationDataComponent>(station);
            SEntMan.EnsureComponent<StationEventEligibleComponent>(station);
            Server.System<ServerStationSystem>().AddGridToStation(station, map.GridCoords.EntityId);
            var ticker = Server.System<ServerGameTicker>();
            EntProtoId ruleId = "CorticalBorerInfestation";
            Assert.That(ticker.StartGameRule(ruleId, out var rule), Is.True);
            var activeRule = rule!.Value.AsNullable();
            Assert.That(ticker.IsGameRuleActive(activeRule), Is.True);
            AssertReportOnce();

            SEntMan.DeleteEntity(worm);
            Assert.That(objectives.GetProgress(willing, mind), Is.EqualTo(willingProgress));
            Assert.That(objectives.GetProgress(eggs, mind), Is.EqualTo(eggProgress));
            Assert.That(objectives.GetProgress(survive, mind), Is.EqualTo(0f));
            Assert.That(ticker.EndGameRule(activeRule), Is.True);
            AssertReportOnce();

            void AssertReportOnce()
            {
                var report = new RoundEndTextAppendEvent();
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref report);
                Assert.That(report.Text.Split("EggReportBorer", StringSplitOptions.None).Length - 1, Is.EqualTo(1));
                Assert.That(report.Text.Split("OtherReportBorer", StringSplitOptions.None).Length - 1, Is.EqualTo(1));
                Assert.That(report.Text, Does.Not.Contain("UnclaimedReportBorer"));
            }
        });
    }

    [TestCase("MobCorticalBorer")]
    [TestCase("CorticalBorerEgg")]
    [TestCase("SpawnPointGhostCorticalBorer")]
    public async Task AllBorerGhostRolesRequireTheSamePlaytime(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var entity = SSpawnAtPosition(prototype, map.GridCoords);
            var role = SComp<GhostRoleComponent>(entity);
            var command = SProtoMan.Index(Captain).PlayTimeTracker.Id;
            var medical = SProtoMan.Index(Chemist).PlayTimeTracker.Id;
            Assert.That(Meets(100 * 3600 - 1, 10 * 3600, 30 * 3600), Is.False);
            Assert.That(Meets(100 * 3600, 10 * 3600 - 1, 30 * 3600), Is.False);
            Assert.That(Meets(100 * 3600, 10 * 3600, 30 * 3600 - 1), Is.False);
            Assert.That(Meets(100 * 3600, 10 * 3600, 30 * 3600), Is.True);

            bool Meets(int total, int commandSeconds, int medicalSeconds)
            {
                var times = new Dictionary<string, TimeSpan>
                {
                    [PlayTimeTrackingShared.TrackerOverall] = TimeSpan.FromSeconds(total),
                    [command] = TimeSpan.FromSeconds(commandSeconds),
                    [medical] = TimeSpan.FromSeconds(medicalSeconds),
                };
                return JobRequirements.TryRequirementsMet(role.Requirements, times, out _, SEntMan, SProtoMan, null);
            }
        });
    }

    [Test]
    public async Task PrivateStatusIconsDoNotShowToOtherPlayers()
    {
        var map = await Pair.CreateTestMap();
        await Client.WaitAssertion(() =>
        {
            var borer = CSpawnAtPosition("MobCorticalBorer", map.CGridCoords);
            var human = CSpawnAtPosition("MobHuman", map.CGridCoords);
            var icon = new StatusIconData { VisibleToGhosts = false, VisibleToOwner = false };
            var system = Client.System<StatusIconSystem>();

            Assert.That(CComp<StatusIconComponent>(borer).HideFromOthers, Is.True);
            Assert.That(system.IsVisible((borer, CComp<MetaDataComponent>(borer)), icon), Is.False);
            Assert.That(system.IsVisible((human, CComp<MetaDataComponent>(human)), icon), Is.True);
        });
    }

    [Test]
    public async Task InfestationIsEligibleInAntagEventPoolsAndSpawnsGhostMarkers()
    {
        var map = await Pair.CreateTestMap();
        var gridUid = map.GridCoords.EntityId;
        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var grid = SComp<MapGridComponent>(gridUid);
            var floor = maps.GetTileRef(gridUid, grid, map.GridCoords).Tile;
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(gridUid, grid, new Vector2i(x, y), floor);

            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.824779f;
            moles[(int) Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(
                SComp<TransformComponent>(gridUid).MapUid!.Value, false,
                new GasMixture(moles, Atmospherics.T20C));

            var station = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<StationDataComponent>(station);
            SEntMan.EnsureComponent<StationEventEligibleComponent>(station);
            Server.System<ServerStationSystem>().AddGridToStation(station, gridUid);
        });

        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            EntProtoId rule = "CorticalBorerInfestation";
            var events = Server.System<EventManagerSystem>();
            var settings = events.AllEvents().Single(entry => entry.Key.ID == rule.Id).Value;
            Assert.That(settings.Weight, Is.EqualTo(2f));
            Assert.That(settings.MinimumPlayers, Is.EqualTo(12));
            Assert.That(settings.EarliestStart, Is.EqualTo(20));
            Assert.That(settings.ReoccurrenceDelay, Is.EqualTo(45));
            Assert.That(settings.MaxOccurrences, Is.Null);
            Assert.That(events.AvailableEvents(11, TimeSpan.FromMinutes(90)).Keys.Any(proto => proto.ID == rule.Id), Is.False);
            Assert.That(events.AvailableEvents(100, TimeSpan.FromMinutes(90)).Keys.Any(proto => proto.ID == rule.Id), Is.True);

            var protoMan = Server.ResolveDependency<IPrototypeManager>();
            foreach (var tableId in new ProtoId<EntityTablePrototype>[] { "BasicAntagEventsTable", "SecretPlusTable" })
            {
                var table = protoMan.Index(tableId).Table;
                Assert.That(events.TryBuildLimitedEvents(table, out var eligible, TimeSpan.FromMinutes(90), 100), Is.True);
                Assert.That(eligible.Keys.Any(proto => proto.ID == rule.Id), Is.True, $"{tableId}: cortical rule must be selectable");
            }
            var calm = protoMan.Index(new ProtoId<EntityTablePrototype>("BasicCalmEventsTable")).Table;
            Assert.That(Server.System<EntityTableSystem>().ListSpawns(calm).Any(entry => entry.spawn == rule), Is.False);
            Assert.That(Server.System<ServerStationSystem>().TryFindRandomTile(out _, out _, out _, out _), Is.True,
                "The event needs a valid station tile.");

            var ticker = Server.System<ServerGameTicker>();
            Assert.That(ticker.StartGameRule(rule), Is.True);

            var count = 0;
            var query = SEntMan.EntityQueryEnumerator<GhostRoleMobSpawnerComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out var spawner, out var meta))
            {
                if (meta.EntityPrototype?.ID != "SpawnPointGhostCorticalBorer")
                    continue;
                Assert.That(spawner.Prototype?.Id, Is.EqualTo("MobCorticalBorer"));
                Assert.That(spawner.AvailableTakeovers, Is.EqualTo(1));
                count++;
            }
            Assert.That(count, Is.InRange(1, 2));
            var worms = SEntMan.EntityQueryEnumerator<CorticalBorerComponent>();
            Assert.That(worms.MoveNext(out _, out _), Is.False);

            ProtoId<GlobalAntagonistPrototype> antagonistId = "CorticalBorer";
            var antagonist = protoMan.Index(antagonistId);
            Assert.That(antagonist.Entities.Any(proto => proto.Id == "MobCorticalBorer"), Is.True);
        });
    }
}

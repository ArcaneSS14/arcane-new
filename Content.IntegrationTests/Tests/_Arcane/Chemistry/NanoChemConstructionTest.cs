using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Chemistry;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Content.IntegrationTests.Tests.Interaction;
using Content.Arcane.Shared.Chemistry;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Guidebook;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Research.Prototypes;
using Content.Shared.UserInterface;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Chemistry;

public sealed class NanoChemConstructionTest : InteractionTest
{
    private const string Terminal = "NanoChemWallTerminal";
    private const string EmaggedTerminal = "NanoChemWallTerminalEmagged";
    private const string Frame = "NanoChemWallFrame";
    private const string Board = "NanoChemCircuitboard";

    [Test]
    public async Task InstallAndRecoverOriginalBoard()
    {
        await BuildWallFrame(verifyWallRequired: true);

        await InteractUsing("APCElectronics");
        AssertPrototype(Frame);

        var board = SEntMan.GetEntity(await PlaceInHands(Board));
        await Interact();
        AssertPrototype(Terminal);
        await Server.WaitAssertion(() =>
        {
            var container = SEntMan.GetComponent<ContainerManagerComponent>(SEntMan.GetEntity(Target!.Value));
            Assert.That(container.Containers["board"].ContainedEntities, Is.EqualTo(new[] { board }));
        });

        await InteractUsing(Pry);
        AssertPrototype(Terminal);
        await PrepareServicePanel();
        await InteractUsing(Pry);
        AssertPrototype(Frame);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(board));
            Assert.That(SEntMan.GetComponent<ContainerManagerComponent>(SEntMan.GetEntity(Target!.Value))
                .Containers["board"].ContainedEntities, Is.Empty);
        });
        await InteractUsing(Screw);
        AssertDeleted();
        await FindEntity((Steel, 3));
    }

    private async Task PrepareServicePanel()
    {
        var terminal = SEntMan.GetEntity(Target!.Value);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedPowerReceiverSystem>().SetPowerDisabled(terminal, true);
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedPowerReceiverSystem>().IsPowered(terminal), Is.False);
            var panel = SEntMan.GetComponent<WiresPanelComponent>(terminal);
            var wires = SEntMan.System<SharedWiresSystem>();
            Assert.That(wires.TogglePanel(terminal, panel, open: true, SPlayer), Is.False,
                "Without chemistry access, the service panel must stay closed.");
            var access = SEntMan.EnsureComponent<AccessComponent>(SPlayer);
            SEntMan.System<SharedAccessSystem>().TrySetTags(SPlayer, ["Chemistry"], access);
            Assert.That(wires.TogglePanel(terminal, panel, open: true, SPlayer), Is.True,
                "The permitted operator must be able to open the unpowered service panel.");
        });
        await RunTicks(5);
    }

    private async Task BuildWallFrame(bool verifyWallRequired = false)
    {
        TargetCoords = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(PlayerCoords).Offset(Vector2.UnitY));
        await SetTile(Plating, grid: MapData.Grid);
        if (verifyWallRequired)
            await StartConstruction(Terminal, shouldSucceed: false);
        await Spawn("WallSolid");
        await StartConstruction(Terminal);
        await InteractUsing(Steel, 3);
        await RunTicks(8);
        Assert.That(Target?.IsClientSide(), Is.False, "The server did not create the wall frame.");
        AssertPrototype(Frame);
    }

    [Test]
    public async Task OnlySequencerUnlocksIndividualTerminal()
    {
        await BuildWallFrame();
        await InteractUsing(Board);
        AssertPrototype(Terminal);
        var second = SEntMan.GetEntity(await Spawn(Terminal, PlayerCoords));
        var target = SEntMan.GetEntity(Target!.Value);
        var emag = SEntMan.System<EmagSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(target).Anchored, Is.True));
        await Activate();
        await InteractUsing("Emag");
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(target, NanoChemUiKey.Key, SPlayer), Is.False);
            Assert.That(emag.CheckFlag(target, EmagType.Interaction), Is.False);
        });

        var power = SEntMan.System<SharedPowerReceiverSystem>();
        await Server.WaitPost(() => power.SetNeedsPower(target, false));
        await RunTicks(15);
        await Activate();
        await Server.WaitAssertion(() =>
        {
            Assert.That(power.IsPowered(target), Is.True, "The fixture must supply power.");
            Assert.That(ui.IsUiOpen(target, NanoChemUiKey.Key, SPlayer), Is.True);
            Assert.That(ui.TryGetUiState<NanoChemUiState>(target, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var policy = prototypes.Index(state!.Catalog);
            var reactions = policy.GetRecipes(prototypes, state.ShowRestricted).Select(reaction => reaction.ID).ToArray();
            var reagents = policy.GetReagents(prototypes, state.ShowRestricted).Select(reagent => reagent.ID).ToArray();
            Assert.That(state.ShowRestricted, Is.False);
            Assert.That(state.CanEditSettings, Is.False);
            Assert.That(reactions, Does.Contain("Bicaridine").And.Contain("Pax"));
            Assert.That(reactions, Does.Not.Contain("Nocturine").And.Not.Contain("Mojito"));
            Assert.That(reagents, Does.Contain("Bicaridine").And.Contain("Pax").And.Contain("Iron"));
            Assert.That(reagents, Does.Not.Contain("BlindToxin").And.Not.Contain("Mojito").And.Not.Contain("Echion"));
            Assert.That(reactions, Does.Contain("BloodBreakdown").And.Contain("CarbonDioxideBreakdown"));
        });

        await InteractUsing("AccessBreaker");
        await Server.WaitAssertion(() =>
            Assert.That(emag.CheckFlag(target, EmagType.Interaction), Is.False));

        await InteractUsing("Emag");
        uint session = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(emag.CheckFlag(target, EmagType.Interaction), Is.True);
            Assert.That(emag.CheckFlag(second, EmagType.Interaction), Is.False);
            Assert.That(ui.TryGetUiState<NanoChemUiState>(target, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var policy = prototypes.Index(state!.Catalog);
            var reactions = policy.GetRecipes(prototypes, state.ShowRestricted).Select(reaction => reaction.ID).ToArray();
            var reagents = policy.GetReagents(prototypes, state.ShowRestricted).Select(reagent => reagent.ID).ToArray();
            Assert.That(state.ShowRestricted, Is.True);
            Assert.That(state.CanEditSettings, Is.True);
            session = state.Session;
            Assert.That(reactions, Does.Contain("Nocturine").And.Contain("Faoli"));
            Assert.That(reactions, Does.Not.Contain("Mojito"));
            Assert.That(reagents, Does.Contain("BlindToxin").And.Contain("Echion").And.Not.Contain("Mojito"));
        });

        var settings = NanoChemSettings.Standard with { SecondVessel = true };
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, settings));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(target).Settings, Is.EqualTo(settings)));

        await PrepareServicePanel();
        await InteractUsing(Pry);
        AssertPrototype(Frame);
        await InteractUsing(Board);
        AssertPrototype(Terminal);
        var rebuilt = SEntMan.GetEntity(Target!.Value);
        await Server.WaitAssertion(() =>
            Assert.That(emag.CheckFlag(rebuilt, EmagType.Interaction), Is.False));
    }

    [Test]
    public async Task StaleFreeSnapshotDoesNotOpenAnOccupiedTerminal()
    {
        await BuildWallFrame();
        await InteractUsing(Board);
        var target = Target!.Value;
        var terminal = SEntMan.GetEntity(target);
        var otherPlayer = await Spawn("InteractionTestMob", PlayerCoords);
        var otherOperator = SEntMan.GetEntity(otherPlayer);
        var serverUi = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(terminal, false));
        await RunTicks(15);

        await Server.WaitAssertion(() =>
        {
            serverUi.OpenUi(terminal, NanoChemUiKey.Key, otherOperator);
            Assert.That(serverUi.IsUiOpen(terminal, NanoChemUiKey.Key, otherOperator), Is.True);
        });

        await Client.WaitAssertion(() =>
        {
            var clientTerminal = CEntMan.GetEntity(target);
            var activation = CEntMan.GetComponent<ActivatableUIComponent>(clientTerminal);
            var clientUi = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(activation.CurrentSingleUser, Is.Null, "The client must still see the previous free snapshot.");
            Assert.That(CEntMan.System<ActivatableUISystem>().InteractUI(CPlayer, clientTerminal, activation), Is.False);
            Assert.That(clientUi.TryGetOpenUi(clientTerminal, NanoChemUiKey.Key, out _), Is.False);
            clientUi.OpenUi(clientTerminal, NanoChemUiKey.Key, CPlayer);
            Assert.That(clientUi.TryGetOpenUi(clientTerminal, NanoChemUiKey.Key, out _), Is.False);

            // Occupancy can also be known while the other player's BUI actor is private.
            var activatable = CEntMan.System<ActivatableUISystem>();
            activatable.SetCurrentSingleUser(clientTerminal, ToClient(otherPlayer), activation);
            Assert.That(clientUi.IsUiOpen(clientTerminal, NanoChemUiKey.Key), Is.False);
            Assert.That(activatable.InteractUI(CPlayer, clientTerminal, activation), Is.False);
            Assert.That(clientUi.TryGetOpenUi(clientTerminal, NanoChemUiKey.Key, out _), Is.False);
            activatable.SetCurrentSingleUser(clientTerminal, null, activation);
        });

        await Server.WaitAssertion(() =>
        {
            var activation = SEntMan.GetComponent<ActivatableUIComponent>(terminal);
            SEntMan.System<ActivatableUISystem>().InteractUI(SPlayer, terminal, activation);
            Assert.That(serverUi.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.False);
            Assert.That(serverUi.IsUiOpen(terminal, NanoChemUiKey.Key, otherOperator), Is.True);
            serverUi.CloseUi(terminal, NanoChemUiKey.Key, otherOperator);
        });

        await Activate();
        await Client.WaitAssertion(() =>
        {
            var clientUi = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(clientUi.TryGetOpenUi(CEntMan.GetEntity(target), NanoChemUiKey.Key, out var bui), Is.True);
            Assert.That(bui!.IsOpened, Is.True, "Server approval must still open the real client window.");
        });
    }

    [Test]
    public async Task EmaggedPrototypeStartsUnlockedButStillNeedsPowerAndMount()
    {
        var standard = SEntMan.GetEntity(await Spawn(Terminal, PlayerCoords));
        var target = await Spawn(EmaggedTerminal, PlayerCoords);
        var terminal = SEntMan.GetEntity(target);
        var emag = SEntMan.System<EmagSystem>();
        var power = SEntMan.System<SharedPowerReceiverSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(emag.CheckFlag(standard, EmagType.Interaction), Is.False);
            Assert.That(emag.CheckFlag(terminal, EmagType.Interaction), Is.True);
            Assert.That(SEntMan.GetComponent<TransformComponent>(terminal).Anchored, Is.True);
            Assert.That(power.IsPowered(terminal), Is.False);
        });

        await Activate(target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.False);
            power.SetNeedsPower(terminal, false);
        });

        await RunTicks(15);
        await Activate(target);
        await RunTicks(15);
        uint session = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.True);
            Assert.That(ui.TryGetUiState<NanoChemUiState>(terminal, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state!.ShowRestricted, Is.True);
            Assert.That(state.CanEditSettings, Is.True);
            session = state.Session;
            Assert.That(ProtoMan.Index(state.Catalog).GetReagents(ProtoMan, state.ShowRestricted).Select(reagent => reagent.ID),
                Does.Contain("Echion").And.Not.Contain("Mojito"));
        });

        var settings = NanoChemSettings.Standard with { SecondVessel = true };
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, settings with { TransferCost = 0 }), target);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(terminal).Settings, Is.EqualTo(NanoChemSettings.Standard)));
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, settings), target);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(terminal).Settings, Is.EqualTo(settings)));

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().Unanchor(terminal));

        await RunTicks(20);
        await Activate(target);
        await Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.False));
    }

    [Test]
    public async Task LosingPowerOrMountReleasesTerminal()
    {
        await BuildWallFrame();
        await InteractUsing(Board);
        var terminal = SEntMan.GetEntity(Target!.Value);
        var power = SEntMan.System<SharedPowerReceiverSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitPost(() => power.SetNeedsPower(terminal, false));
        await RunTicks(15);
        await Activate();
        await Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.True));

        await Server.WaitPost(() => power.SetPowerDisabled(terminal, true));
        await RunTicks(20);
        await Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.False));
        await Activate();
        await Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.False));

        await Server.WaitPost(() => power.SetPowerDisabled(terminal, false));
        await RunTicks(15);
        await Activate();
        await Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.True));
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().Unanchor(terminal));
        await RunTicks(20);
        await Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.False));
    }

    [TestCase(Terminal, true)]
    [TestCase(Frame, false)]
    public async Task WallHardwareIsDestructible(string prototype, bool hasBoard)
    {
        await BuildWallFrame();
        if (hasBoard)
            await InteractUsing(Board);
        AssertPrototype(prototype);
        var target = SEntMan.GetEntity(Target!.Value);
        EntityUid? board = null;
        await Server.WaitPost(() =>
        {
            if (hasBoard)
            {
                var container = SEntMan.GetComponent<ContainerManagerComponent>(target).Containers["board"];
                board = container.ContainedEntities.Single();
            }

            // Test ordinary destruction: the game's separate overkill threshold deliberately leaves no salvage.
            FixedPoint2 amount = hasBoard ? 100 : 60;
            var damage = new DamageSpecifier { DamageDict = new() { ["Blunt"] = amount }, PartDamageVariation = 0 };
            SEntMan.System<DamageableSystem>().TryChangeDamage(target, damage,
                ignoreResistances: true, ignoreGlobalModifiers: true, canMiss: false);
        });
        await RunTicks(10);
        AssertDeleted();
        await Server.WaitAssertion(() =>
        {
            // Salvage spawns at wall coordinates and can lie outside the interaction fixture's lookup bounds.
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>(includePaused: true)
                .Any(meta => meta.EntityPrototype?.ID == "SheetSteel1"), Is.True);
            if (board is not { } recovered)
                return;

            Assert.That(SEntMan.EntityExists(recovered), Is.True);
            Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(recovered), Is.False);
        });
    }

    [TestCase("en-US", "NanoChem Chemical Terminal", "Restricted reaction index")]
    [TestCase("ru-RU", "Химический терминал NanoChem", "Нелицензированная картотека")]
    public async Task GuidePagesRender(string culture, string standardTitle, string restrictedTitle)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var previous = loc.DefaultCulture!;
            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                var chemist = prototypes.Index(new ProtoId<GuideEntryPrototype>("Chemist"));
                Assert.That(chemist.Children.Select(entry => entry.Id), Does.Contain("ArcaneNanoChem"));
                foreach (var (id, title) in new[]
                         {
                             ("ArcaneNanoChem", standardTitle),
                             ("ArcaneNanoChemRestricted", restrictedTitle),
                         })
                {
                    var entry = prototypes.Index<GuideEntryPrototype>(id);
                    var path = parser.ResolveDocumentPath(entry.Text);
                    var text = resources.ContentFileReadAllText(path);
                    Assert.That(text, Does.Contain(title));
                    Assert.That(parser.TryAddMarkup(new Document(), text), Is.True);
                }
            }
            finally
            {
                loc.SetCulture(previous);
            }
        });
    }

    [Test]
    public async Task TerminalKeepsWorkspaceAndOnlyChemistryCanConfigureIt()
    {
        await BuildWallFrame();
        await InteractUsing(Board);
        var terminal = SEntMan.GetEntity(Target!.Value);
        var stranger = SEntMan.GetEntity(await Spawn("InteractionTestMob", PlayerCoords));
        var power = SEntMan.System<SharedPowerReceiverSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitPost(() => power.SetNeedsPower(terminal, false));
        await RunTicks(15);
        await Activate();

        var preset = NanoChemSettings.Standard with
        {
            Surplus = 45,
            ToleranceUnit = NanoChemToleranceUnit.Units,
            SecondVessel = true,
        };
        uint session = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<NanoChemUiState>(terminal, NanoChemUiKey.Key, out var state), Is.True);
            session = state!.Session;
            Assert.That(state.CanEditSettings, Is.False);
            Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, SPlayer), Is.True);
            ui.OpenUi(terminal, NanoChemUiKey.Key, stranger);
            Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, stranger), Is.False);
        });

        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, preset));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(terminal).Settings, Is.EqualTo(NanoChemSettings.Standard)));

        await Server.WaitPost(() =>
        {
            var access = SEntMan.EnsureComponent<AccessComponent>(SPlayer);
            SEntMan.System<SharedAccessSystem>().TrySetTags(SPlayer, ["Chemistry"], access);
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<NanoChemUiState>(terminal, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state!.CanEditSettings, Is.False, "Rights changes must not republish the opening snapshot.");
            Assert.That(state.Session, Is.EqualTo(session));
        });
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, preset with { TransferCost = 0 }));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(terminal).Settings, Is.EqualTo(NanoChemSettings.Standard)));
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, preset));

        var work = NanoChemWorkspace.Empty with
        {
            Tab = NanoChemTab.Synthesis, SynthesisReagent = "Bruizine", Stage = "stage-2", Vessel = 3,
            Orders = [new NanoChemOrder("Bruizine", 50000)],
        };
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveWorkspaceMessage(session, work with
        {
            Group = "not-a-group", Stage = "stage--1",
        }));
        await Server.WaitAssertion(() =>
        {
            var clean = SEntMan.GetComponent<NanoChemServerComponent>(terminal).Workspace;
            Assert.That(clean.Group, Is.Null);
            Assert.That(clean.Stage, Is.Null);
        });
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveWorkspaceMessage(session, work));
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveWorkspaceMessage(session, work with
        {
            Orders = [new NanoChemOrder("Nocturine", 10000)],
        }));
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveCatalogPositionMessage(session, "late", 24, "Nocturine"));
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveCatalogPositionMessage(session, "bad\u202Equery", 8, "Bruizine"));
        await Server.WaitAssertion(() =>
        {
            var server = SEntMan.GetComponent<NanoChemServerComponent>(terminal);
            Assert.That(server.Workspace.CatalogQuery, Is.EqualTo("late"));
            Assert.That(server.Workspace.CatalogReagent, Is.Null);
            Assert.That(server.Workspace.Orders, Is.EqualTo(work.Orders));
            Assert.That(ui.TryGetUiState<NanoChemUiState>(terminal, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state!.Workspace.Orders, Is.Empty, "Saving work must not republish a snapshot to the current editor.");
        });

        await Server.WaitPost(() => SEntMan.RemoveComponent<AccessComponent>(SPlayer));
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<NanoChemUiState>(terminal, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state!.CanEditSettings, Is.False);
        });
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveSettingsMessage(session, NanoChemSettings.Standard));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(terminal).Settings, Is.EqualTo(preset)));

        await CloseBui(NanoChemUiKey.Key);
        await Server.WaitAssertion(() =>
        {
            ui.OpenUi(terminal, NanoChemUiKey.Key, stranger);
            Assert.That(ui.IsUiOpen(terminal, NanoChemUiKey.Key, stranger), Is.True);
            Assert.That(ui.TryGetUiState<NanoChemUiState>(terminal, NanoChemUiKey.Key, out var state), Is.True);
            Assert.That(state!.CanEditSettings, Is.False);
            Assert.That(state.Session, Is.Not.EqualTo(session));
            Assert.That(state.Settings, Is.EqualTo(preset));
            Assert.That(state.Workspace.Tab, Is.EqualTo(work.Tab));
            Assert.That(state.Workspace.CatalogOffset, Is.EqualTo(24));
            Assert.That(state.Workspace.Stage, Is.EqualTo(work.Stage));
            Assert.That(state.Workspace.Orders, Is.EqualTo(work.Orders));
            ui.CloseUi(terminal, NanoChemUiKey.Key, stranger);
        });

        await Activate();
        await SendBui(NanoChemUiKey.Key, new NanoChemSaveWorkspaceMessage(session, NanoChemWorkspace.Empty));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<NanoChemServerComponent>(terminal).Workspace.Orders, Is.EqualTo(work.Orders),
                "A delayed packet from an earlier operator session must not overwrite the workspace."));
    }

    [Test]
    public async Task GuidebookBruizineExerciseYieldsPureBruizine()
    {
        async Task<EntityUid> SpawnJug(string prototype = "Jug") =>
            SEntMan.GetEntity(await Spawn(prototype, PlayerCoords));

        var carbon = await SpawnJug("JugCarbon");
        var oxygen = await SpawnJug("JugOxygen");
        var sugar = await SpawnJug("JugSugar");
        var lithium = await SpawnJug("JugLithium");
        var first = await SpawnJug();
        var second = await SpawnJug();
        var third = await SpawnJug();

        await Server.WaitAssertion(() =>
        {
            var solution = SEntMan.System<SharedSolutionContainerSystem>();
            var transfer = SEntMan.System<SolutionTransferSystem>();
            var lids = SEntMan.System<OpenableSystem>();
            foreach (var jug in new[] { carbon, oxygen, sugar, lithium, first, second, third })
                lids.SetOpen(jug);

            void Pour(EntityUid from, EntityUid to, int units)
            {
                var amount = FixedPoint2.New(units);
                var settings = SEntMan.GetComponent<SolutionTransferComponent>(from);
                Assert.That(settings.CanChangeTransferAmount, Is.True);
                Assert.That(amount, Is.InRange(settings.MinimumTransferAmount, settings.MaximumTransferAmount));
                Assert.That(solution.TryGetDrainableSolution(from, out var source, out _), Is.True);
                Assert.That(solution.TryGetRefillableSolution(to, out var target, out _), Is.True);
                Assert.That(transfer.Transfer(new(SPlayer, from, source!.Value, to, target!.Value, amount)), Is.EqualTo(amount));
            }

            void AssertPure(EntityUid jug, string reagent, int units)
            {
                Assert.That(solution.TryGetDrainableSolution(jug, out _, out var contents), Is.True);
                var amount = FixedPoint2.New(units);
                Assert.That(contents!.Volume, Is.EqualTo(amount));
                Assert.That(contents.GetReagentQuantity(new ReagentId(reagent, null)), Is.EqualTo(amount));
            }

            Pour(oxygen, first, 9);
            Pour(sugar, first, 9);
            Pour(carbon, first, 9);
            AssertPure(first, "Inaprovaline", 27);

            Pour(first, second, 25);
            Pour(carbon, second, 25);
            AssertPure(first, "Inaprovaline", 2);
            AssertPure(second, "Bicaridine", 50);

            Pour(second, third, 50);
            Pour(lithium, third, 45);
            Pour(sugar, third, 50);
            AssertPure(third, "Bruizine", 100);
        });
    }

    [Test]
    public async Task CatalogUsesReagentGroupsAndExcludesDrinksInBothModes()
    {
        await Server.WaitAssertion(() =>
        {
            var id = new ProtoId<NanoChemCatalogPrototype>("NanoChemStationCatalog");
            var catalog = ProtoMan.Index(id);
            var recipe = new ProtoId<LatheRecipePrototype>(Board);
            Assert.That(ProtoMan.Index(new ProtoId<LatheRecipePackPrototype>("MedicalBoardsStatic")).Recipes,
                Does.Contain(recipe));
            Assert.That(ProtoMan.Index(new ProtoId<TechnologyPrototype>("ChemSynthesis")).RecipeUnlocks,
                Does.Contain(recipe));
            var standard = catalog.GetRecipes(ProtoMan, false).Select(recipe => recipe.ID).ToHashSet();
            var unlocked = catalog.GetRecipes(ProtoMan, true).Select(recipe => recipe.ID).ToHashSet();
            Assert.That(standard, Does.Contain("Bicaridine").And.Contain("Pax"));
            Assert.That(standard, Does.Not.Contain("Nocturine").And.Not.Contain("Faoli"));
            Assert.That(unlocked, Does.Contain("Nocturine").And.Contain("Faoli").And.Contain("Pax"));
            Assert.That(standard, Does.Not.Contain("Mojito"));
            Assert.That(unlocked, Does.Not.Contain("Mojito").And.Not.Contain("SyndicateBomb"));
        });
    }
}

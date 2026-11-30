// Arcane-Start
#nullable enable
using System.Linq;
using Content.Arcane.Common.Preferences;
using Content.Arcane.Common.SiliconStanding;
using Content.Arcane.Shared.Body.Part;
using Content.Arcane.Shared.ERP;
using Content.Arcane.Shared.ErpPanel;
using Content.Arcane.Shared.ErpPanel.Requirements;
using Content.Arcane.Shared.Silicons;
using Content.IntegrationTests.Fixtures;
using Content.Server.Preferences.Managers;
using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class SiliconInteractionsPortTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    [Test]
    public async Task SupportedModelUsesPlayerProfileAndModestyWithoutDuplicatingActions()
    {
        var map = await Pair.CreateTestMap();
        var previous = ServerSession!.AttachedEntity;
        EntityUid borg = default, action = default;
        var exposed = new ExposedBodyPartRequirement { Part = ErpBodyPartType.Groin };
        try
        {
            await Server.WaitAssertion(() =>
            {
                borg = SSpawnAtPosition("BorgChassisGenericDullahan", map.GridCoords);
                Assert.That(SEntMan.HasComponent<SiliconInteractableComponent>(borg), Is.True);
                Assert.That(SComp<SiliconInteractableComponent>(borg).Adult, Is.False);
                Server.PlayerMan.SetAttachedEntity(ServerSession, borg);
                var profile = (HumanoidCharacterProfile) Server.Resolve<IServerPreferencesManager>()
                    .GetPreferences(ServerSession.UserId).SelectedCharacter;
                var silicon = SComp<SiliconInteractableComponent>(borg);
                Assert.That(silicon.Adult, Is.EqualTo(profile.Age >= HumanoidCharacterProfile.ErpMinAge));
                Assert.That(silicon.Sex, Is.EqualTo(profile.Sex));
                Assert.That(SComp<ErpStatusComponent>(borg).Preference,
                    Is.EqualTo(silicon.Adult ? profile.ErpPreference : ErpPreference.No));
                var requirement = new SexRequirement { Sexes = [profile.Sex] };
                Assert.That(requirement.IsAvailable(borg, SEntMan), Is.True);
                var selected = new BorgSubtypeSelectedEvent();
                SEntMan.EventBus.RaiseLocalEvent(borg, ref selected);
                SEntMan.EventBus.RaiseLocalEvent(borg, ref selected);
                var actions = Server.System<SharedActionsSystem>();
                var matches = actions.GetActions(borg).Where(e =>
                    SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "ActionToggleSiliconModesty").ToArray();
                Assert.That(matches, Has.Length.EqualTo(1));
                action = matches.Single().Owner;
                Assert.That(actions.GetAction(action)!.Value.Comp.Predicted, Is.False);
                Assert.That(exposed.IsAvailable(borg, SEntMan), Is.False);
                Assert.That(actions.PerformAction(borg, actions.GetAction(action)!.Value), Is.True);
                Assert.That(exposed.IsAvailable(borg, SEntMan), Is.True);
            });
            await Pair.RunTicksSync(75);
            await Server.WaitAssertion(() =>
            {
                var actions = Server.System<SharedActionsSystem>();
                Assert.That(actions.PerformAction(borg, actions.GetAction(action)!.Value), Is.True);
                Assert.That(exposed.IsAvailable(borg, SEntMan), Is.False);
                Server.PlayerMan.SetAttachedEntity(ServerSession, previous);
                Assert.That(SComp<SiliconInteractableComponent>(borg).Adult, Is.False);
                Assert.That(SComp<ErpStatusComponent>(borg).Preference, Is.EqualTo(ErpPreference.No));
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previous));
        }
    }

    [Test]
    public async Task LeavingSupportedModelsRemovesOnlyGrantedComponents()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var borg = SSpawnAtPosition("BorgChassisSelectable", map.GridCoords);
            var original = SEntMan.EnsureComponent<ArousalComponent>(borg);
            var subtype = SComp<BorgSwitchableSubtypeComponent>(borg);
            subtype.BorgSubtype = "generic_dullahan";
            var changed = new BorgSubtypeSelectedEvent();
            SEntMan.EventBus.RaiseLocalEvent(borg, ref changed);
            Assert.That(SEntMan.HasComponent<SiliconInteractableComponent>(borg), Is.True);
            Assert.That(SEntMan.HasComponent<ErpPanelOwnerComponent>(borg), Is.True);
            subtype.BorgSubtype = "generic_bugborg";
            SEntMan.EventBus.RaiseLocalEvent(borg, ref changed);
            Assert.That(SEntMan.HasComponent<SiliconInteractableComponent>(borg), Is.False);
            Assert.That(SEntMan.HasComponent<ErpPanelOwnerComponent>(borg), Is.False);
            Assert.That(SComp<ArousalComponent>(borg), Is.SameAs(original));
            Assert.That(Server.System<SharedActionsSystem>().GetActions(borg).Any(e =>
                SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "ActionToggleSiliconModesty"), Is.False);
        });
    }
}
// Arcane-End

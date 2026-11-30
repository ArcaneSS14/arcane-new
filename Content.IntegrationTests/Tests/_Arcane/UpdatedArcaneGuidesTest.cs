using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Guidebook;
using Content.Shared.Roles;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class UpdatedArcaneGuidesTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    private static readonly string[] UpdatedDocuments =
    [
        "/ServerInfo/_Arcane/Guidebook/SOP/Alerts/Alerts.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Alerts/Amber.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Alerts/Blue.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Alerts/Green.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Alerts/Protocol.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/CentralCommand/NanoTrasenRep.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Command/Adjutant.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Info.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Legal/InternalAffairsAgent.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Security/Detective.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Security/HeadOfSecurity.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Security/Info.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Security/Officer.xml",
        "/ServerInfo/_Arcane/Guidebook/SOP/Security/Warden.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T0.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T1.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T2.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T3.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T6.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T7.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Laws/Laws-T9.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/Procedures.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/PunishmentTypes.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/SpaceLawIntro.xml",
        "/ServerInfo/_Arcane/Guidebook/SpaceLaw/SpaceRights.xml",
        "/ServerInfo/_Arcane/SpeciesDescriptions/HumanoidXeno.xml"
    ];

    [Test]
    public async Task UpdatedDocumentsParseAndSecurityRolesCanReachThem()
    {
        await Client.WaitAssertion(() =>
        {
            var parser = Client.Resolve<DocumentParsingManager>();
            var resources = Client.Resolve<IResourceManager>();
            foreach (var path in UpdatedDocuments)
            {
                using var reader = resources.ContentFileReadText(new ResPath(path));
                using var document = new Document();
                Assert.That(parser.TryAddMarkup(document, reader.ReadToEnd()), Is.True, path);
            }
            foreach (var job in new[] { "SecurityOfficer", "SecurityCadet", "Detective", "Warden", "HeadOfSecurity", "Brigmedic" })
            {
                var role = CProtoMan.Index<JobPrototype>(job);
                Assert.That(role.Guides, Does.Contain(new ProtoId<GuideEntryPrototype>("SOP-Alerts")), job);
                foreach (var guide in role.Guides)
                    Assert.That(CProtoMan.HasIndex(guide), Is.True, $"{job}: {guide}");
            }
        });
    }
}

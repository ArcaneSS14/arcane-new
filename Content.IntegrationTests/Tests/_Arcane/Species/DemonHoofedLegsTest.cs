using System.Linq;
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Fixtures;
using Content.Medical.Shared.Abductor;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Trauma.Server.Abductor;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Species;

[TestFixture]
public sealed class DemonHoofedLegsTest : GameTest
{
    private static readonly EntProtoId MobDemon = "MobDemon";
    private static readonly EntProtoId OrganDemonFootLeft = "OrganDemonFootLeft";
    private static readonly ProtoId<OrganCategoryPrototype> LegLeft = "LegLeft";
    private static readonly ProtoId<OrganCategoryPrototype> FootLeft = "FootLeft";
    private static readonly ProtoId<OrganCategoryPrototype> FootRight = "FootRight";

    [Test]
    public async Task EditorShowsOneLegChoiceOnlyForArcana()
    {
        await Client.WaitAssertion(() =>
        {
            var editor = new HumanoidProfileEditor(
                Client.ResolveDependency<IClientPreferencesManager>(),
                Client.ResolveDependency<IConfigurationManager>(),
                CEntMan,
                Client.ResolveDependency<IFileDialogManager>(),
                Client.ResolveDependency<ILogManager>(),
                Client.ResolveDependency<IPlayerManager>(),
                Client.ResolveDependency<IPrototypeManager>(),
                Client.ResolveDependency<IResourceCache>(),
                Client.ResolveDependency<JobRequirementsManager>(),
                Client.ResolveDependency<MarkingManager>());
            try
            {
                var row = editor.FindControl<BoxContainer>("LegShapeRow");
                var button = editor.FindControl<OptionButton>("LegShapeButton");
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Demon", Sex.Male);
                editor.SetProfile(profile, null);
                Assert.That(row.Visible, Is.True);
                Assert.That(button.ItemCount, Is.EqualTo(2));
                Assert.That(button.SelectedId, Is.Zero);
                profile.Appearance.Markings[LegLeft] = new()
                {
                    [HumanoidVisualLayers.LLegShape] = [new Marking("DemonLLegHoofed", [Color.White])],
                };
                editor.SetProfile(profile, null);
                Assert.That(button.SelectedId, Is.EqualTo(1));
                Assert.That(editor.Profile!.Appearance.Markings[FootRight][HumanoidVisualLayers.RFootShape].Single().MarkingId.Id,
                    Is.EqualTo("DemonRFootHoofed"));
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male), null);
                Assert.That(row.Visible, Is.False);
            }
            finally
            {
                editor.FindControl<ProfilePreviewSpriteView>("SpriteView").ClearPreview();
            }
        });
    }

    [Test]
    public async Task EditorChangesAllFourLayersInOneUpdate()
    {
        await Client.WaitAssertion(() =>
        {
            var manager = Client.ResolveDependency<MarkingManager>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Demon", Sex.Male);
            var appearance = profile.Appearance;
            var model = new MarkingsViewModel
            {
                PairDemonLegs = true,
                OrganProfileData = manager.GetProfileData(profile.Species, profile.Sex, appearance.SkinColor, appearance.EyeColor),
                OrganData = manager.GetMarkingData(profile.Species),
                Markings = appearance.Markings,
            };
            var changes = 0;
            var hiddenLayers = 0;
            model.MarkingsReset += () => changes++;
            foreach (var (organ, data) in model.OrganData)
            {
                foreach (var layer in data.Layers.Where(DemonLegShape.IsShapeLayer))
                {
                    var picker = new OrganMarkingPicker(model, organ, [layer], data.Group);
                    Assert.That(picker.Empty, Is.True, layer.ToString());
                    hiddenLayers++;
                }
            }

            Assert.That(hiddenLayers, Is.EqualTo(4));
            model.SetDemonLegShape(appearance, true);
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(model.IsMarkingSelected(LegLeft, HumanoidVisualLayers.LLegShape, "DemonLLegHoofed"));
            Assert.That(model.IsMarkingSelected("LegRight", HumanoidVisualLayers.RLegShape, "DemonRLegHoofed"));
            Assert.That(model.IsMarkingSelected(FootLeft, HumanoidVisualLayers.LFootShape, "DemonLFootHoofed"));
            Assert.That(model.IsMarkingSelected(FootRight, HumanoidVisualLayers.RFootShape, "DemonRFootHoofed"));
            model.SetDemonLegShape(appearance, false);
            Assert.That(changes, Is.EqualTo(2));
            Assert.That(model.IsMarkingSelected(FootRight, HumanoidVisualLayers.RFootShape, "DemonRFootDefault"));
        });
    }

    [Test]
    public async Task LegacyHoofSelectionBecomesAPairAndCanBeReversed()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Demon", Sex.Female);
            var appearance = profile.Appearance;
            appearance.Markings[FootLeft] = new()
            {
                [HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootHoofed", [Color.Cyan])],
            };

            var paired = HumanoidCharacterAppearance.EnsureValid(appearance, "Demon", Sex.Female);
            Check(paired, "Hoofed");
            Assert.That(paired.Markings[FootLeft][HumanoidVisualLayers.LFootShape][0].MarkingColors[0], Is.EqualTo(Color.Cyan));

            DemonLegShape.Apply(paired.Markings, paired.SkinColor, paired.EyeColor, SProtoMan, false);
            Check(HumanoidCharacterAppearance.EnsureValid(paired, "Demon", Sex.Female), "Default");
            DemonLegShape.Apply(paired.Markings, paired.SkinColor, paired.EyeColor, SProtoMan, true);
            Check(HumanoidCharacterAppearance.EnsureValid(paired, "Demon", Sex.Female), "Hoofed");
        });

        static void Check(HumanoidCharacterAppearance appearance, string suffix)
        {
            var markings = appearance.Markings;
            Assert.That(markings[LegLeft][HumanoidVisualLayers.LLegShape].Single().MarkingId.Id, Is.EqualTo($"DemonLLeg{suffix}"));
            Assert.That(markings["LegRight"][HumanoidVisualLayers.RLegShape].Single().MarkingId.Id, Is.EqualTo($"DemonRLeg{suffix}"));
            Assert.That(markings[FootLeft][HumanoidVisualLayers.LFootShape].Single().MarkingId.Id, Is.EqualTo($"DemonLFoot{suffix}"));
            Assert.That(markings[FootRight][HumanoidVisualLayers.RFootShape].Single().MarkingId.Id, Is.EqualTo($"DemonRFoot{suffix}"));
        }
    }

    [TestCase("ClothingShoesColorBlack", "shoes", Sex.Male)]
    [TestCase("ClothingShoesColorWhite", "shoes", Sex.Female)]
    [TestCase("ClothingShoesBootsJackFilled", "shoes", Sex.Male)]
    [TestCase("ClothingShoesClown", "shoes-wide", Sex.Male)]
    [TestCase("ClothingShoesBootsCommandMaid", "shoes-maid", Sex.Female)]
    [TestCase("ClothingShoesBootsJackToeless", "shoes-open", Sex.Male)]
    [TestCase("ClothingShoesBootsJackTall", "shoes-cuff", Sex.Female)]
    [TestCase("ClothingShoesBootsJackToeless", "shoes-open", Sex.Futanari)]
    public async Task HoofMapsRequireBothLegsAndFeet(string boots, string bootState, Sex sex)
    {
        var map = await Pair.CreateTestMap();
        EntityUid demon = default;
        NetEntity net = default;
        ProfilePreviewSpriteView preview = default!;
        await Server.WaitAssertion(() =>
        {
            demon = SSpawnAtPosition(MobDemon, map.GridCoords);
            net = SEntMan.GetNetEntity(demon);
            SEntMan.System<HumanoidProfileSystem>().SetSex((demon, SComp<HumanoidProfileComponent>(demon)), sex);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(demon, SSpawnAtPosition(boots, map.GridCoords), "shoes", true, true));
            Assert.That(inventory.TryEquip(demon, SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", map.GridCoords), "jumpsuit", true, true));
        });

        foreach (var side in new[] { "left", "right", "both", "none" })
        {
            var left = side is "left" or "both" ? "Hoofed" : "Default";
            var right = side is "right" or "both" ? "Hoofed" : "Default";
            Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> Shapes() => new()
            {
                [LegLeft] = new() { [HumanoidVisualLayers.LLegShape] = [new Marking($"DemonLLeg{left}", [Color.White])] },
                [FootLeft] = new() { [HumanoidVisualLayers.LFootShape] = [new Marking($"DemonLFoot{left}", [Color.White])] },
                ["LegRight"] = new() { [HumanoidVisualLayers.RLegShape] = [new Marking($"DemonRLeg{right}", [Color.White])] },
                [FootRight] = new() { [HumanoidVisualLayers.RFootShape] = [new Marking($"DemonRFoot{right}", [Color.White])] },
            };

            await Server.WaitPost(() => SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(demon, Shapes()));
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Demon", sex);
                foreach (var (organ, shapes) in Shapes())
                    profile.Appearance.Markings[organ] = shapes;

                if (side == "left")
                {
                    preview = new ProfilePreviewSpriteView();
                    preview.LoadPreview(profile);
                    Equip("shoes", boots);
                    Equip("jumpsuit", "ClothingUniformJumpsuitColorGrey");
                }
                else
                    preview.ReloadProfilePreview(profile);

                Check(CEntMan.GetEntity(net));
                Check(preview.PreviewDummy);
                if (side == "none")
                    preview.ClearPreview();

                void Equip(string slot, string id)
                {
                    var inventory = CEntMan.System<InventorySystem>();
                    if (inventory.TryGetSlotEntity(preview.PreviewDummy, slot, out var old))
                        CEntMan.DeleteEntity(old.Value);
                    var item = CSpawn(id);
                    Assert.That(inventory.TryEquip(preview.PreviewDummy, item, slot, true, true));
                }

                void Check(EntityUid uid)
                {
                    var sprites = Client.System<SpriteSystem>();
                    var sprite = CComp<SpriteComponent>(uid);
                    SpriteComponent.Layer Layer(string key) => sprites.LayerMapTryGet(uid, key, out var i, false)
                        ? (SpriteComponent.Layer) sprite[i] : null;
                    string State(string key) => Layer(key)?.State.Name;

                    void CheckPart(string key, string expected)
                    {
                        var far = Layer(key + "-mixed-stance");
                        Assert.That(far?.State.Name, Is.EqualTo(expected), key);
                        if (far == null)
                            return;

                        Assert.That(far.Visible, Is.True, key);
                        Assert.That(far.Color, Is.EqualTo(Layer(key)?.Color), key);
                    }

                    CheckPart("DemonRLegDefault-r_leg", side == "left" ? "r_leg" : null);
                    CheckPart("DemonRFootDefault-r_foot", side == "left" ? "r_foot" : null);
                    CheckPart("DemonLLegDefault-l_leg", side == "right" ? "l_leg" : null);
                    CheckPart("DemonLFootDefault-l_foot", side == "right" ? "l_foot" : null);
                    Assert.That(Layer("shoes-0")?.Visible, Is.True);
                    Assert.That(Layer("jumpsuit-0")?.Visible, Is.True);
                    var doll = uid == preview.PreviewDummy;
                    var female = sex != Sex.Male;
                    var shoes = side == "both" ? bootState : null;
                    var suit = side == "both"
                        ? female ? "jumpsuit-female-round" : "jumpsuit"
                        : female ? "jumpsuit-female" : null;
                    if (boots is "ClothingShoesColorBlack" or "ClothingShoesColorWhite")
                        Assert.That(State("shoes-1-displacement"), Is.EqualTo(shoes));
                    Assert.That(State("shoes-0-displacement"), Is.EqualTo(shoes), $"{side}, doll={doll}");
                    Assert.That(State("jumpsuit-0-displacement"), Is.EqualTo(suit), $"{side}, doll={doll}");
                }
            });
        }
    }

    [Test]
    public async Task DisguiseRestorePreservesGraftedDemonFootAndDoesNotReturnMissingFoot()
    {
        var map = await Pair.CreateTestMap();
        NetEntity demonNet = default;
        EntityUid demon = default;
        EntityUid graftedFoot = default;

        await Server.WaitAssertion(() =>
        {
            demon = SSpawnAtPosition(MobDemon, map.GridCoords);
            demonNet = SEntMan.GetNetEntity(demon);

            var visualBody = SEntMan.System<SharedVisualBodySystem>();
            visualBody.ApplyMarkings(demon, new()
            {
                [LegLeft] = new()
                {
                    [HumanoidVisualLayers.LLegShape] = [new Marking("DemonLLegHoofed", [Color.White])],
                },
                [FootLeft] = new()
                {
                    [HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootHoofed", [Color.Lime])],
                },
            });

            var disguise = SEntMan.System<AbductorVestDisguiseSystem>();
            disguise.ApplyDisguise(demon);

            var body = SEntMan.System<BodySystem>();
            var originalRightFoot = body.GetOrgan(demon, FootRight)!.Value;
            var originalLeftFoot = body.GetOrgan(demon, FootLeft)!.Value;
            Assert.That(SEntMan.TryGetComponent<AbductorDisguiseStateComponent>(demon, out var disguiseState), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(disguiseState!.OriginalOrgans, Is.Not.Null);
                Assert.That(disguiseState.OriginalOrgans, Does.Contain(originalLeftFoot).And.Contain(originalRightFoot));
                Assert.That(disguiseState.OriginalOrganData, Is.Not.Null);
                Assert.That(disguiseState.OriginalOrganData, Does.ContainKey(originalLeftFoot).And.ContainKey(originalRightFoot));
                Assert.That(disguiseState.OriginalProfile, Is.Not.Null);
            });

            Assert.That(body.RemoveOrgan(demon, originalRightFoot), Is.True);
            Assert.That(body.RemoveOrgan(demon, originalLeftFoot), Is.True);

            graftedFoot = SSpawnAtPosition(OrganDemonFootLeft, map.GridCoords);
            Assert.That(body.InsertOrgan(demon, graftedFoot), Is.True);
            visualBody.ApplyMarkings(demon, new()
            {
                [FootLeft] = new()
                {
                    [HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootHoofed", [Color.Cyan])],
                },
            });

            disguise.RestoreAppearance(demon);

            Assert.That(body.GetOrgan(demon, FootRight), Is.Null);
            Assert.That(body.GetOrgan(demon, FootLeft), Is.EqualTo(graftedFoot));

            var graftedMarkings = SComp<VisualOrganMarkingsComponent>(graftedFoot);
            Assert.That(graftedMarkings.Markings[HumanoidVisualLayers.LFootShape], Has.Count.EqualTo(1));
            Assert.That(graftedMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingId, Is.EqualTo("DemonLFootHoofed"));
            Assert.That(graftedMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingColors, Is.EqualTo(new[] { Color.Cyan }));

            var leftLeg = body.GetOrgan(demon, LegLeft)!.Value;
            var legMarkings = SComp<VisualOrganMarkingsComponent>(leftLeg);
            Assert.That(legMarkings.Markings[HumanoidVisualLayers.LLegShape][0].MarkingId, Is.EqualTo("DemonLLegHoofed"));
        });

        await Pair.RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var clientDemon = CEntMan.GetEntity(demonNet);
            var sprites = Client.System<SpriteSystem>();
            var sprite = CComp<SpriteComponent>(clientDemon);

            Assert.That(sprites.LayerMapTryGet(clientDemon, "DemonLFootHoofed-l_foot_digi", out var footLayer, false), Is.True);
            var footLayerData = (SpriteComponent.Layer) sprite[footLayer];
            Assert.That(footLayerData.Visible, Is.True);
            Assert.That(footLayerData.Color, Is.EqualTo(Color.Cyan));
            Assert.That(sprites.LayerMapTryGet(clientDemon, "DemonLLegHoofed-l_leg_digi", out var legLayer, false), Is.True);
            Assert.That(((SpriteComponent.Layer) sprite[legLayer]).Visible, Is.True);
        });
    }

    [Test]
    public async Task ReinsertedEmptyDemonFootGetsDefaultShapeWhileColoredHoofStaysIntact()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var demon = SSpawnAtPosition(MobDemon, map.GridCoords);
            var body = SEntMan.System<BodySystem>();
            var visualBody = SEntMan.System<SharedVisualBodySystem>();

            var originalFoot = body.GetOrgan(demon, FootLeft)!.Value;
            Assert.That(body.RemoveOrgan(demon, originalFoot), Is.True);

            var freshFoot = SSpawnAtPosition(OrganDemonFootLeft, map.GridCoords);
            Assert.That(body.InsertOrgan(demon, freshFoot), Is.True);

            var freshMarkings = SComp<VisualOrganMarkingsComponent>(freshFoot);
            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape], Has.Count.EqualTo(1));
            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingId, Is.EqualTo("DemonLFootDefault"));

            visualBody.ApplyMarkings(demon, new()
            {
                [FootLeft] = new()
                {
                    [HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootHoofed", [Color.Magenta])],
                },
            });
            Assert.That(body.RemoveOrgan(demon, freshFoot), Is.True);
            Assert.That(body.InsertOrgan(demon, freshFoot), Is.True);

            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape], Has.Count.EqualTo(1));
            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingId, Is.EqualTo("DemonLFootHoofed"));
            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingColors, Is.EqualTo(new[] { Color.Magenta }));
        });
    }

    [Test]
    public async Task MixedLegAndFootShapesSwitchFootSpriteStateWithLegShape()
    {
        var map = await Pair.CreateTestMap();
        NetEntity demonNet = default;
        EntityUid demon = default;

        await Server.WaitPost(() =>
        {
            demon = SSpawnAtPosition(MobDemon, map.GridCoords);
            demonNet = SEntMan.GetNetEntity(demon);
            SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(demon, new()
            {
                [LegLeft] = new()
                {
                    [HumanoidVisualLayers.LLegShape] = [new Marking("DemonLLegDefault", [Color.White])],
                },
                [FootLeft] = new()
                {
                    [HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootHoofed", [Color.Cyan])],
                },
            });
        });

        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var clientDemon = CEntMan.GetEntity(demonNet);
            var sprites = Client.System<SpriteSystem>();
            var sprite = CComp<SpriteComponent>(clientDemon);
            var layer = sprites.LayerMapGet(clientDemon, "DemonLFootHoofed-l_foot_digi");
            Assert.That(((SpriteComponent.Layer) sprite[layer]).State.Name, Is.EqualTo("l_foot_digi_straight"));
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(demon, new()
            {
                [LegLeft] = new()
                {
                    [HumanoidVisualLayers.LLegShape] = [new Marking("DemonLLegHoofed", [Color.White])],
                },
            });
        });

        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var clientDemon = CEntMan.GetEntity(demonNet);
            var sprites = Client.System<SpriteSystem>();
            var sprite = CComp<SpriteComponent>(clientDemon);
            var layer = sprites.LayerMapGet(clientDemon, "DemonLFootHoofed-l_foot_digi");
            Assert.That(((SpriteComponent.Layer) sprite[layer]).State.Name, Is.EqualTo("l_foot_digi"));
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(demon, new()
            {
                [FootLeft] = new()
                {
                    [HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootDefault", [Color.White])],
                },
            });
        });

        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var clientDemon = CEntMan.GetEntity(demonNet);
            var sprites = Client.System<SpriteSystem>();
            var sprite = CComp<SpriteComponent>(clientDemon);
            var layer = sprites.LayerMapGet(clientDemon, "DemonLFootDefault-l_foot");
            Assert.That(((SpriteComponent.Layer) sprite[layer]).State.Name, Is.EqualTo("l_foot_digi_base"));
        });
    }
}

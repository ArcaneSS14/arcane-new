using System;
using System.Linq;
using Content.Client.Clothing;
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Fixtures;
using Content.Medical.Shared.Abductor;
using Content.Shared.Body;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Trauma.Server.Abductor;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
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

    [Test]
    public async Task HoofMapsRequireBothLegsAndFeet()
    {
        const Sex sex = Sex.Female;
        const string shoes = "ClothingShoesColorWhite";
        const string jumpsuit = "ClothingUniformJumpsuitColorGrey";
        var map = await Pair.CreateTestMap();
        EntityUid demon = default;
        NetEntity net = default;
        ProfilePreviewSpriteView preview = null;
        await Server.WaitAssertion(() =>
        {
            demon = SSpawnAtPosition(MobDemon, map.GridCoords);
            net = SEntMan.GetNetEntity(demon);
            SEntMan.System<HumanoidProfileSystem>().SetSex((demon, SComp<HumanoidProfileComponent>(demon)), sex);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(demon, SSpawnAtPosition(shoes, map.GridCoords), "shoes", true, true));
            Assert.That(inventory.TryEquip(demon, SSpawnAtPosition(jumpsuit, map.GridCoords), "jumpsuit", true, true));
        });

        try
        {
            await CheckFit(hoofed: true);
            await CheckFit(hoofed: false);
            await CheckFit(hoofed: true);
            await CheckFit(hoofed: true, missingFoot: true);
        }
        finally
        {
            await Client.WaitPost(() => preview?.ClearPreview());
        }

        async Task CheckFit(bool hoofed, bool missingFoot = false)
        {
            await Server.WaitAssertion(() =>
            {
                var bodies = SEntMan.System<BodySystem>();
                Assert.That(bodies.GetOrgan(demon, FootRight), Is.Not.Null);
                if (missingFoot)
                    Assert.That(bodies.RemoveOrgan(demon, bodies.GetOrgan(demon, FootRight)!.Value), Is.True);
                else
                    SEntMan.System<SharedVisualBodySystem>().ApplyProfileTo(demon, ArcanaProfile(sex, hoofed));
            });

            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var bodies = CEntMan.System<BodySystem>();
                if (preview is null)
                {
                    preview = new ProfilePreviewSpriteView();
                    preview.LoadPreview(ArcanaProfile(sex, hoofed), showClothes: false, showUnderwear: false);
                    var inventory = CEntMan.System<InventorySystem>();
                    Assert.That(inventory.TryEquip(preview.PreviewDummy, CSpawn(shoes), "shoes", true, true));
                    Assert.That(inventory.TryEquip(preview.PreviewDummy, CSpawn(jumpsuit), "jumpsuit", true, true));
                }
                else if (missingFoot)
                {
                    CEntMan.DeleteEntity(bodies.GetOrgan(preview.PreviewDummy, FootRight)!.Value);
                    CEntMan.System<ClientClothingSystem>().RefreshHoofFit(preview.PreviewDummy);
                }
                else
                    preview.ReloadProfilePreview(ArcanaProfile(sex, hoofed));

                var useHoofMap = hoofed && !missingFoot;
                var sprites = Client.System<SpriteSystem>();
                foreach (var wearer in new[] { CEntMan.GetEntity(net), preview.PreviewDummy })
                {
                    Assert.That(bodies.GetOrgan(wearer, LegLeft), Is.Not.Null);
                    Assert.That(bodies.GetOrgan(wearer, "LegRight"), Is.Not.Null);
                    Assert.That(bodies.GetOrgan(wearer, FootLeft), Is.Not.Null);
                    Assert.That(bodies.GetOrgan(wearer, FootRight).HasValue, Is.EqualTo(!missingFoot));
                    var sprite = CComp<SpriteComponent>(wearer);
                    Assert.That(Layer("shoes-0")?.Visible, Is.True);
                    Assert.That(Layer("shoes-1")?.Visible, Is.True);
                    Assert.That(Layer("jumpsuit-0")?.Visible, Is.True);
                    Assert.That(Layer("shoes-0-displacement")?.State.Name, Is.EqualTo(useHoofMap ? "shoes" : null));
                    Assert.That(Layer("shoes-1-displacement")?.State.Name, Is.EqualTo(useHoofMap ? "shoes" : null));
                    Assert.That(Layer("jumpsuit-0-displacement")?.State.Name,
                        Is.EqualTo(useHoofMap ? "jumpsuit-female-round" : "jumpsuit-female"));

                    SpriteComponent.Layer Layer(string key) => sprites.LayerMapTryGet(wearer, key, out var i, false)
                        ? (SpriteComponent.Layer) sprite[i] : null;
                }
            });
        }
    }

    [Test]
    public async Task HoofMapsMatchClothingAtlasSizesAndStates()
    {
        await Client.WaitAssertion(() =>
        {
            // Check prototype data and atlases without creating another map or equipping entities.
            var factory = CEntMan.ComponentFactory;
            var resources = Client.ResolveDependency<IResourceCache>();
            Assert.That(CProtoMan.Index(MobDemon).TryComp<InventoryComponent>(out var inventory, factory), Is.True);
            var maps = inventory!.HoofDisplacements;
            Assert.That(maps, Is.Not.Null);

            foreach (var (item, key, state) in new[]
            {
                ("ClothingShoesColorBlack", "shoes", "shoes"),
                ("ClothingShoesColorWhite", "shoes", "shoes"),
                ("ClothingShoesBootsJackFilled", "shoes", "shoes"),
                ("ClothingShoesClown", "shoes-wide", "shoes-wide"),
                ("ClothingShoesBootsCommandMaid", "shoes", "shoes-maid"),
                ("ClothingShoesBootsJackToeless", "shoes-open", "shoes-open"),
                ("ClothingShoesBootsJackTall", "shoes-cuff", "shoes-cuff"),
                ("ClothingUniformJumpsuitColorGrey", "jumpsuit", "jumpsuit"),
                ("ClothingUniformJumpsuitColorGrey", "jumpsuit-female", "jumpsuit-female-round"),
            })
            {
                Assert.That(CProtoMan.Index<EntityPrototype>(item).TryComp<ClothingComponent>(out var clothing, factory), Is.True);
                if (key.StartsWith("shoes", StringComparison.Ordinal))
                    Assert.That(clothing!.HoofFit ?? "shoes", Is.EqualTo(key), item);

                var size = ReadRsi(clothing!.RsiPath!).Size;
                Assert.That(size.X, Is.EqualTo(size.Y), item);
                Assert.That(maps!.TryGetValue(key, out var map), Is.True, key);
                Assert.That(map!.SizeMaps.TryGetValue(size.X, out var layer), Is.True, item);
                Assert.That(layer!.State, Is.EqualTo(state), item);
                var rsi = ReadRsi(layer.RsiPath!);
                Assert.That(rsi.Size, Is.EqualTo(size), item);
                Assert.That(rsi.TryGetState(state, out _), Is.True, item);
            }

            RSI ReadRsi(string path) => resources.GetResource<RSIResource>(SpriteSystem.TextureRoot / path).RSI;
        });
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
            visualBody.ApplyProfileTo(demon, ArcanaProfile(Sex.Male, true, Color.Lime));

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

            var donor = SSpawnAtPosition(MobDemon, map.GridCoords);
            visualBody.ApplyProfileTo(donor, ArcanaProfile(Sex.Male, true, Color.Cyan));
            graftedFoot = body.GetOrgan(donor, FootLeft)!.Value;
            Assert.That(body.RemoveOrgan(donor, graftedFoot), Is.True);
            Assert.That(body.InsertOrgan(demon, graftedFoot), Is.True);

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

            visualBody.ApplyProfileTo(demon, ArcanaProfile(Sex.Male, true, Color.Magenta));
            Assert.That(body.RemoveOrgan(demon, freshFoot), Is.True);
            Assert.That(body.InsertOrgan(demon, freshFoot), Is.True);

            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape], Has.Count.EqualTo(1));
            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingId, Is.EqualTo("DemonLFootHoofed"));
            Assert.That(freshMarkings.Markings[HumanoidVisualLayers.LFootShape][0].MarkingColors, Is.EqualTo(new[] { Color.Magenta }));
        });
    }

    [Test]
    public async Task GraftedFootKeepsItsDonorMarkingButRendersInTheOwnersForm()
    {
        var map = await Pair.CreateTestMap();
        NetEntity net = default;

        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<BodySystem>();
            var appearance = SEntMan.System<SharedVisualBodySystem>();
            var receiver = SSpawnAtPosition(MobDemon, map.GridCoords);
            net = SEntMan.GetNetEntity(receiver);
            var donor = SSpawnAtPosition(MobDemon, map.GridCoords);
            appearance.ApplyProfileTo(donor, ArcanaProfile(Sex.Male, true, Color.Cyan));

            var original = bodies.GetOrgan(receiver, FootLeft)!.Value;
            var graft = bodies.GetOrgan(donor, FootLeft)!.Value;
            Assert.That(bodies.RemoveOrgan(receiver, original), Is.True);
            Assert.That(bodies.RemoveOrgan(donor, graft), Is.True);
            Assert.That(bodies.InsertOrgan(receiver, graft), Is.True);
            Assert.That(bodies.GetOrgan(receiver, FootLeft), Is.EqualTo(graft));

            var source = SComp<VisualOrganMarkingsComponent>(graft).Markings[HumanoidVisualLayers.LFootShape][0];
            Assert.That(source.MarkingId.Id, Is.EqualTo("DemonLFootHoofed"));
            Assert.That(source.MarkingColors, Is.EqualTo(new[] { Color.Cyan }));
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(net);
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet(uid, "DemonLFootDefault-l_foot", out var foot, false), Is.True);
            Assert.That(((SpriteComponent.Layer) CComp<SpriteComponent>(uid)[foot]).Visible, Is.True);
            Assert.That(sprites.LayerMapTryGet(uid, "DemonLFootHoofed-l_foot_digi", out _, false), Is.False);
        });
    }

    private static HumanoidCharacterProfile ArcanaProfile(Sex sex, bool hoofed, Color? leftColor = null)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Demon", sex);
        var appearance = profile.Appearance;
        DemonLegShape.Apply(appearance.Markings, appearance.SkinColor, appearance.EyeColor,
            IoCManager.Resolve<IPrototypeManager>(), hoofed);
        if (hoofed && leftColor is { } color)
            appearance.Markings[FootLeft][HumanoidVisualLayers.LFootShape] = [new Marking("DemonLFootHoofed", [color])];
        return profile;
    }
}

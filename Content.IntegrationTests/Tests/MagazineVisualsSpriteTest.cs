using System.Collections.Generic;
using Content.Client.Weapons.Ranged.Components;
using Content.IntegrationTests.Fixtures;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

// Arcane-Start
using System.Linq;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Rounding;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Content.Trauma.Client.Weapons.Ranged;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
// Arcane-End

namespace Content.IntegrationTests.Tests;

/// <summary>
/// Tests all entity prototypes with the MagazineVisualsComponent.
/// </summary>
[TestFixture]
public sealed class MagazineVisualsSpriteTest : GameTest
{
    [Test]
    public async Task MagazineVisualsSpritesExist()
    {
        var pair = Pair;
        var client = pair.Client;
        var toTest = new List<(int, string)>();
        var protos = pair.GetPrototypesWithComponent<MagazineVisualsComponent>();
        var spriteSys = client.System<SpriteSystem>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (proto, _) in protos)
                {
                    var uid = client.EntMan.Spawn(proto.ID);
                    var visuals = client.EntMan.GetComponent<MagazineVisualsComponent>(uid);

                    Assert.That(client.EntMan.TryGetComponent(uid, out SpriteComponent sprite),
                        @$"{proto.ID} has MagazineVisualsComponent but no SpriteComponent.");
                    Assert.That(client.EntMan.HasComponent<AppearanceComponent>(uid),
                        @$"{proto.ID} has MagazineVisualsComponent but no AppearanceComponent.");

                    toTest.Clear();
                    if (spriteSys.LayerMapTryGet((uid, sprite), GunVisualLayers.Mag, out var magLayerId, false))
                        toTest.Add((magLayerId, ""));
                    if (spriteSys.LayerMapTryGet((uid, sprite), GunVisualLayers.MagUnshaded, out var magUnshadedLayerId, false))
                        toTest.Add((magUnshadedLayerId, "-unshaded"));

                    Assert.That(
                        toTest,
                        Is.Not.Empty,
                        @$"{proto.ID} has MagazineVisualsComponent but no Mag or MagUnshaded layer map.");

                    var start = visuals.ZeroVisible ? 0 : 1;
                    foreach (var (id, midfix) in toTest)
                    {
                        Assert.That(spriteSys.TryGetLayer((uid, sprite), id, out var layer, false));
                        var rsi = layer.ActualRsi;
                        for (var i = start; i < visuals.MagSteps; i++)
                        {
                            var state = $"{visuals.MagState}{midfix}-{i}";
                            Assert.That(rsi.TryGetState(state, out _),
                                @$"{proto.ID} has MagazineVisualsComponent with MagSteps = {visuals.MagSteps}, but {rsi.Path} doesn't have state {state}!");
                        }

                        // MagSteps includes the 0th step, so sometimes people are off by one.
                        var extraState = $"{visuals.MagState}{midfix}-{visuals.MagSteps}";
                        Assert.That(rsi.TryGetState(extraState, out _), Is.False,
                            @$"{proto.ID} has MagazineVisualsComponent with MagSteps = {visuals.MagSteps}, but more states exist!");

                        client.EntMan.DeleteEntity(uid);
                    }
                }
            });
        });
    }

    // Arcane-Start
    [Test]
    public async Task OptInAmmoSelectorChargeVisuals()
    {
        await VerifySelectorChargeRefresh();
        var pair = Pair;
        var client = pair.Client;
        var appearance = client.System<AppearanceSystem>();
        var resourceCache = client.ResolveDependency<IResourceCache>();
        var prototypes = client.ProtoMan.EnumeratePrototypes<EntityPrototype>();

        await client.WaitAssertion(() =>
        {
            var wearer = client.EntMan.Spawn();
            client.EntMan.EnsureComponent<InventoryComponent>(wearer);
            try
            {
                var tested = 0;
                foreach (var proto in prototypes)
                {
                    if (proto.Abstract || !proto.Components.TryGetComponent("AmmoSelectorMagazineVisuals", out var component) ||
                        component is not AmmoSelectorMagazineVisualsComponent visuals ||
                        visuals.ChargeVisualMaxStep is not { } maxStep)
                        continue;

                    tested++;
                    var uid = client.EntMan.Spawn(proto.ID);
                    try
                    {
                        var item = client.EntMan.GetComponent<ItemComponent>(uid);
                        Assert.That(item.RsiPath, Is.Not.Null);
                        var rsi = resourceCache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / item.RsiPath!).RSI;
                        appearance.SetData(uid, AmmoVisuals.AmmoMax, 100);
                        appearance.SetData(uid, ToggleableVisuals.Color, Color.Blue);
                        foreach (var (selection, state) in visuals.MagStates)
                        {
                            appearance.SetData(uid, AmmoSelectorVisuals.Selected, selection.Id);
                            var levels = visuals.ModeSteps.TryGetValue(selection, out var modeSteps) ? modeSteps : visuals.MagSteps;
                            foreach (var count in new[] { 0, 1, 50, 80, 100 })
                            {
                                appearance.SetData(uid, AmmoVisuals.AmmoCount, count);
                                var step = ContentHelpers.RoundToLevels(count, 100, levels);
                                var show = step <= maxStep && (step != 0 || visuals.ZeroVisible);
                                var color = visuals.TintChargeFromAmmoSelection && step > 0 ? Color.Blue : Color.White;
                                foreach (var hand in new[] { HandLocation.Left, HandLocation.Right })
                                {
                                    var side = hand.ToString().ToLowerInvariant();
                                    var ev = new GetInhandVisualsEvent(wearer, hand);
                                    client.EntMan.EventBus.RaiseLocalEvent(uid, ev);
                                    CheckLayers(ev.Layers, $"inhand-{side}-arcane-charge", $"inhand-{side}", show, step, state, color, visuals, rsi);
                                    if (show && client.EntMan.HasComponent<WieldableComponent>(uid))
                                    {
                                        Assert.That(rsi.TryGetState($"{state}-unshaded-{step}-wielded-inhand-{side}", out _), Is.True);
                                        if (step == 0 && visuals.ChargeZeroUnderlay)
                                            Assert.That(rsi.TryGetState($"{state}-dark-0-wielded-inhand-{side}", out _), Is.True);
                                    }
                                }

                                foreach (var slot in visuals.EquippedChargeSlots)
                                {
                                    var clothing = client.EntMan.GetComponent<ClothingComponent>(uid);
                                    Assert.That(clothing.RsiPath, Is.Not.Null);
                                    var wornRsi = resourceCache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / clothing.RsiPath!).RSI;
                                    var ev = new GetEquipmentVisualsEvent(wearer, slot);
                                    client.EntMan.EventBus.RaiseLocalEvent(uid, ev);
                                    CheckLayers(ev.Layers, $"{slot}-arcane-charge", "equipped", show, step, state, color, visuals, wornRsi);
                                }
                            }
                        }
                    }
                    finally
                    {
                        client.EntMan.DeleteEntity(uid);
                    }
                }

                Assert.That(tested, Is.GreaterThanOrEqualTo(3));
            }
            finally
            {
                client.EntMan.DeleteEntity(wearer);
            }
        });
    }

    private async Task VerifySelectorChargeRefresh()
    {
        await Server.WaitAssertion(() =>
        {
            var uid = Server.EntMan.Spawn("WeaponEnergyGunLawbringer");
            try
            {
                var selector = Server.EntMan.GetComponent<AmmoSelectorComponent>(uid);
                var modes = selector.Prototypes.Select(id => SProtoMan.Index(id))
                    .Where(mode => mode.FireCost > 0 && mode.Flags.HasFlag(SelectableAmmoFlags.ChangeWeaponFireCost))
                    .OrderBy(mode => mode.FireCost)
                    .ToArray();
                Assert.That(modes.Length, Is.GreaterThanOrEqualTo(2));
                var cheap = modes[0];
                var expensive = modes[^1];
                Assert.That(expensive.FireCost, Is.GreaterThan(cheap.FireCost));

                var charge = (cheap.FireCost + expensive.FireCost) / 2f;
                var battery = Server.System<SharedBatterySystem>();
                var selectorSystem = Server.System<SelectableAmmoSystem>();
                var appearance = Server.System<SharedAppearanceSystem>();
                Assert.That(selectorSystem.TrySetProto((uid, selector), cheap.ID), Is.True);
                battery.SetCharge(uid, charge);
                CheckAppearance(true);
                Assert.That(selectorSystem.TrySetProto((uid, selector), expensive.ID), Is.True);
                CheckAppearance(false);
                Assert.That(selectorSystem.TrySetProto((uid, selector), cheap.ID), Is.True);
                CheckAppearance(true);

                void CheckAppearance(bool hasAmmo)
                {
                    Assert.That(appearance.TryGetData<int>(uid, AmmoVisuals.AmmoCount, out var count), Is.True);
                    Assert.That(count > 0, Is.EqualTo(hasAmmo));
                    Assert.That(appearance.TryGetData<bool>(uid, AmmoVisuals.HasAmmo, out var canFire), Is.True);
                    Assert.That(canFire, Is.EqualTo(hasAmmo));
                    Assert.That(battery.GetCharge(uid).Charge, Is.EqualTo(charge));
                }
            }
            finally
            {
                Server.EntMan.DeleteEntity(uid);
            }
        });
    }

    private static void CheckLayers(
        List<(string, PrototypeLayerData)> layers, string key, string suffix,
        bool show, int step, string state, Color color,
        AmmoSelectorMagazineVisualsComponent visuals, Robust.Client.Graphics.RSI rsi)
    {
        var layer = layers.Find(x => x.Item1 == key).Item2;
        var housing = layers.Find(x => x.Item1 == $"{key}-housing").Item2;
        if (!show)
        {
            Assert.That(layer, Is.Null);
            Assert.That(housing, Is.Null);
            return;
        }

        var expected = $"{state}-unshaded-{step}-{suffix}";
        Assert.That(layer, Is.Not.Null);
        Assert.That(layer!.State, Is.EqualTo(expected));
        Assert.That(layer.Color, Is.EqualTo(color));
        Assert.That(rsi.TryGetState(expected, out _), Is.True);

        if (step == 0 && visuals.ChargeZeroUnderlay)
        {
            var dark = $"{state}-dark-0-{suffix}";
            Assert.That(housing, Is.Not.Null);
            Assert.That(housing!.State, Is.EqualTo(dark));
            Assert.That(housing.Shader, Is.Empty);
            Assert.That(rsi.TryGetState(dark, out _), Is.True);
        }
        else
            Assert.That(housing, Is.Null);
    }
    // Arcane-End
}

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Client.EnvironmentThemes;
using Content.Arcane.Shared.EnvironmentThemes;
using Content.Client.Construction;
using Content.Client.RCD;
using Content.Client.Sprites;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.EnvironmentThemes;

public sealed partial class EnvironmentThemeTest
{
    [Test]
    public async Task PrototypeAndResourceIntegrity()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(CProtoMan.EnumeratePrototypes<EnvironmentThemePrototype>().Count(theme => theme.IsDefault), Is.EqualTo(1));
            var sources = new HashSet<ResPath>();
            foreach (var theme in CProtoMan.EnumeratePrototypes<EnvironmentThemePrototype>())
            {
                Assert.That(CProtoMan.TryIndex(theme.DefaultAirlockTheme, out _), Is.True);
                foreach (var group in theme.Rules.GroupBy(rule => rule.SourceRsi))
                    AssertRuleFilters(group.Select(rule => rule.Prototypes));
                foreach (var rule in theme.Rules)
                {
                    sources.Add(rule.SourceRsi);
                    Rsi(rule.SourceRsi);
                    var target = Rsi(rule.TargetRsi);
                    if (rule.IconState is { } icon)
                        Assert.That(target.TryGetState(icon, out _), Is.True, $"{rule.TargetRsi}: {icon}");
                    if (rule.Smoothing is { } smoothing)
                    {
                        for (var i = 0; i < 8; i++)
                            Assert.That(target.TryGetState(smoothing.Base + i, out _), Is.True, rule.TargetRsi.ToString());
                    }
                    if (rule.SecretDoor is not { } secret)
                        continue;
                    var wall = Rsi(secret.WallRsi);
                    Assert.That(secret.Mask, Has.Count.EqualTo(19));
                    for (var i = 0; i < 8; i++)
                        Assert.That(wall.TryGetState(secret.Base + i, out _), Is.True, secret.WallRsi.ToString());
                }
            }

            foreach (var theme in CProtoMan.EnumeratePrototypes<AirlockThemePrototype>())
            {
                foreach (var group in theme.AirlockRules.GroupBy(rule => rule.SourceBodyRsi))
                    AssertRuleFilters(group.Select(rule => rule.Prototypes));
                foreach (var rule in theme.AirlockRules)
                {
                    sources.Add(rule.SourceBodyRsi);
                    Rsi(rule.SourceBodyRsi);
                    Rsi(rule.TargetBodyRsi);
                    var effects = Rsi(rule.TargetEffectsRsi);
                    if (rule.ClosedPanelSpriteState is { } closed)
                        Assert.That(effects.TryGetState(closed, out _), Is.True, rule.TargetEffectsRsi.ToString());
                }
            }

            var entities = new List<(EntityPrototype Prototype, EntityUid Uid, ResPath Native, int Layers)>();
            foreach (var prototype in CProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.Abstract || !prototype.TryComp(out SpriteComponent? _, CEntMan.ComponentFactory)
                    || PrototypeSpriteHelpers.GetBaseRsiPath(CProtoMan, prototype) is not { } source || !sources.Contains(source))
                    continue;

                var uid = CSpawn(prototype.ID);
                var sprite = CComp<SpriteComponent>(uid);
                entities.Add((prototype, uid, NativePath(sprite), sprite.AllLayers.Count()));
                AssertValidLayers(uid);
            }
            Assert.That(entities, Has.Count.GreaterThan(200), "The test must exercise the effective entity prototypes, not just theme YAML.");

            // Nullspace previews update synchronously. Switch the whole set once in each direction.
            _themes.ApplyTheme(OldEnvironment.Id);
            foreach (var (prototype, uid, _, _) in entities)
            {
                AssertValidLayers(uid);

                if (prototype.TryComp(out IconComponent? icon, CEntMan.ComponentFactory))
                {
                    var ev = new ResolvePrototypeIconEvent(prototype);
                    CEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
                    var rule = EnvironmentRule(icon.Icon.RsiPath);
                    var airlock = AirlockRule(icon.Icon.RsiPath);
                    if (rule != null || airlock != null)
                    {
                        Assert.That(ev.Icon, Is.Not.Null, prototype.ID);
                        Assert.That(Rsi(ev.Icon!.RsiPath).TryGetState(ev.Icon.RsiState, out _), Is.True, prototype.ID);
                    }
                }

                var preview = new ShouldUseEntityPreviewIconEvent(prototype.ID);
                CEntMan.EventBus.RaiseEvent(EventSource.Local, ref preview);
                Assert.That(preview.UseEntityPreview, Is.True, prototype.ID);
            }

            _themes.ApplyTheme(NativeEnvironment.Id);
            foreach (var (prototype, uid, native, count) in entities)
            {
                var sprite = CComp<SpriteComponent>(uid);
                Assert.That(NativePath(sprite), Is.EqualTo(native), prototype.ID);
                Assert.That(sprite.AllLayers.Count(), Is.EqualTo(count), prototype.ID);
                AssertValidLayers(uid);
                CEntMan.DeleteEntity(uid);
            }
        });
    }

    private void AssertRuleFilters(IEnumerable<HashSet<EntProtoId>> filters)
    {
        var seen = new HashSet<EntProtoId>();
        var defaults = 0;
        foreach (var filter in filters)
        {
            if (filter.Count == 0)
                defaults++;
            foreach (var prototype in filter)
            {
                Assert.That(CProtoMan.HasIndex(prototype), Is.True, prototype.Id);
                Assert.That(seen.Add(prototype), Is.True, $"Ambiguous theme rule for {prototype}");
            }
        }
        Assert.That(defaults, Is.LessThanOrEqualTo(1), "At most one fallback rule may own a source atlas.");
    }

    [TestCase("NewArcane", "OldArcaneAirlocks", "NewArcane", "NewArcaneAirlocks")]
    [TestCase("OldArcane", "OldArcaneAirlocks", "OldArcane", "OldArcaneAirlocks")]
    [TestCase("OldArcane", "missing-airlock", "OldArcane", "OldArcaneAirlocks")]
    [TestCase("missing-environment", "OldArcaneAirlocks", "NewArcane", "NewArcaneAirlocks")]
    [TestCase(null, null, "NewArcane", "NewArcaneAirlocks")]
    public async Task ResolverEnforcesEnvironmentPolicy(string? environment, string? airlock, string expectedEnvironment, string expectedAirlock)
    {
        await Client.WaitAssertion(() =>
        {
            var pair = EnvironmentThemeResolver.ResolveEffectivePair(CProtoMan, environment, airlock);
            Assert.That(pair.Environment.Id, Is.EqualTo(expectedEnvironment));
            Assert.That(pair.Airlock.Id, Is.EqualTo(expectedAirlock));
        });
    }
}

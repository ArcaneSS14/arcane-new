// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Surgery;
using Content.Arcane.Shared.Surgery.Tools;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Body.Events;
using Content.Shared.Damage;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Electrocution;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SurgeryResearchPortTest : GameTest
{
    [TestCase("knockdown")]
    [TestCase("paralyze-add")]
    [TestCase("paralyze-update")]
    [TestCase("stamcrit")]
    public async Task NerveSplicingScalesTheRealNativeDisablePathsOnce(string operation)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var subject = SSpawnAtPosition("MobHuman", map.GridCoords);
            var nerves = SEntMan.EnsureComponent<NerveBiowareComponent>(subject);
            nerves.StunMultiplier = 0.5f;
            var stun = Server.System<SharedStunSystem>();
            var expected = 5.0;
            switch (operation)
            {
                case "knockdown": Assert.That(stun.TryKnockdown(subject, TimeSpan.FromSeconds(10), force: true), Is.True); break;
                case "paralyze-add": Assert.That(stun.TryAddParalyzeDuration(subject, TimeSpan.FromSeconds(10)), Is.True); break;
                case "paralyze-update": Assert.That(stun.TryUpdateParalyzeDuration(subject, TimeSpan.FromSeconds(10)), Is.True); break;
                case "stamcrit":
                    Server.System<Content.Shared.Damage.Systems.SharedStaminaSystem>().TakeStaminaDamage(subject, 1000);
                    expected = SComp<Content.Shared.Damage.Components.StaminaComponent>(subject).StunTime.TotalSeconds * 0.5;
                    break;
            }
            double duration;
            if (Server.System<StatusEffectsSystem>().TryGetStatusEffect(subject, "StatusEffectStunned", out var effect))
                duration = (SComp<Content.Shared.StatusEffectNew.Components.StatusEffectComponent>(effect!.Value).EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds;
            else
                duration = (SComp<Content.Shared.Stunnable.KnockedDownComponent>(subject).NextUpdate - SGameTiming.CurTime).TotalSeconds;
            Assert.That(duration, Is.EqualTo(expected).Within(0.05));
        });
    }

    private static readonly ProtoId<NpcFactionPrototype> ResearchFaction = "Syndicate";

    private float BurnDamage(EntityUid patient)
    {
        var total = 0f;
        foreach (var part in Server.System<Content.Medical.Shared.Body.BodyPartSystem>().GetBodyParts(patient))
            total += Server.System<WoundSystem>().GetWoundableSeverityPoint(part.Owner, damageGroup: "Burn").Float();
        return total;
    }

    private EntityUid CreateResearch(EntityUid surgeon, string technology)
    {
        var server = SSpawnAtPosition("ResearchAndDevelopmentServer", SComp<TransformComponent>(surgeon).Coordinates);
        var access = SComp<SurgeryResearchServerComponent>(server);
        access.Faction = ResearchFaction;
        access.StationCrew = false;
        Server.System<NpcFactionSystem>().AddFaction(surgeon, ResearchFaction);
        Server.System<Content.Server.Research.Systems.ResearchSystem>().AddTechnology(server, technology);
        return server;
    }

    private void PrepareTorso(EntityUid patient, EntityUid torso)
    {
        Server.System<StandingStateSystem>().Down(patient);
        SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
        SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
        SEntMan.EnsureComponent<BonesSawedComponent>(torso);
        SEntMan.EnsureComponent<BonesOpenComponent>(torso);
        SEntMan.EnsureComponent<OrgansIncisedComponent>(torso);
    }
}

// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Flash;
using Content.Shared.Mobs;
using Content.Shared.Speech;
using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Movement;
using Content.Trauma.Common.Speech;
using Content.Trauma.Common.Weapons;
using Content.Trauma.Shared.Viewcone;

namespace Content.Trauma.Shared.Genetics.Mutations;

/// <summary>
/// Relays some events from the mutated mob to the mutation entities.
/// </summary>
public sealed partial class MutationRelaySystem : EntitySystem // Arcane-Edit: class > partial class
{
    [Dependency] private MutationSystem _mutation = default!; // Arcane

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MutatableComponent, AfterFlashedEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, FootStepEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, MobStateChangedEvent>(OnMobStateChanged); // Arcane-Edit: RelayEvent > OnMobStateChanged
        SubscribeLocalEvent<MutatableComponent, BleedModifierEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, DamageModifyEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, GetUserMeleeDamageEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, AccentGetEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, SpeechFontOverrideEvent>(RelayEvent);
        SubscribeLocalEvent<MutatableComponent, ModifyViewconeAngleEvent>(RelayEvent);
    }

    // Arcane-Start
    private void OnMobStateChanged(Entity<MutatableComponent> ent, ref MobStateChangedEvent args)
    {
        var loseMutations = args.NewMobState is MobState.Critical or MobState.Dead;
        RelayEvent(ent, ref args);
        // Existing relay enumerates the mutation dictionary; remove only after it has finished.
        if (loseMutations)
            _mutation.RemoveHardCritMutations(ent);
    }
    // Arcane-End

    public void RelayEvent<T>(Entity<MutatableComponent> ent, ref T args) where T: notnull
    {
        foreach (var uid in ent.Comp.Mutations.Values)
        {
            RaiseLocalEvent(uid, ref args);
        }
    }
}

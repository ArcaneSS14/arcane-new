// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Body;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Station.Systems;
using Content.Trauma.Shared.Knowledge.Systems; // Arcane

namespace Content.Trauma.Server.Ghost;

public sealed partial class TraumaGhostRoleSystem : EntitySystem
{
    [Dependency] private StationSpawningSystem _stationSpawning = default!;

    // Use body init event so that skill chip organ special actually manages to find brain
    // Arcane-Edit-Start: wait until SharedKnowledgeSystem copies prototype LanguageSpeaker entries into the brain before job specials install skill chips.
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostRoleComponent, BodyInitEvent>(OnInit,
            after: [typeof(SharedKnowledgeSystem)]);
    }

    private void OnInit(Entity<GhostRoleComponent> ent, ref BodyInitEvent args)
    // Arcane-Edit-End
    {
        if (ent.Comp.JobProto is not { } job)
            return;

        _stationSpawning.DoJobSpecials(job, ent);
    }
}

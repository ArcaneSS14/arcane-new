// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Access.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Station.Systems;
using Robust.Shared.Network; // Arcane-Edit: IGameTiming > INetManager

namespace Content.Trauma.Shared.Antag;

public abstract partial class SharedAntagSummonerSystem : EntitySystem
{
    // Arcane-Edit-Start
    [Dependency] private INetManager _net = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] protected SharedPopupSystem Popup = default!;
    [Dependency] protected StationSystem Station = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<AntagSummonerComponent>(AntagSummonerUiKey.Key, subs =>
        {
            subs.Event<SummonAntagMessage>(OnSummonAntag);
        });
    }

    private void OnSummonAntag(Entity<AntagSummonerComponent> ent, ref SummonAntagMessage args)
    {
        if (!_net.IsServer)
            return;

        if (!_access.IsAllowed(args.Actor, ent))
        {
            Popup.PopupEntity(Loc.GetString("security-grant-access-denied"), ent, args.Actor);
            return;
        }

        if (Station.GetOwningStation(ent.Owner) is not { } station ||
            !TryClaimGrant(ent, station))
        {
            Popup.PopupEntity(Loc.GetString("security-grant-unavailable"), ent, args.Actor, PopupType.SmallCaution);
            return;
        }

        _adminLog.Add(LogType.InteractHand, LogImpact.High,
            $"{args.Actor:user} released a threat reserve with {ent:used} for a {ent.Comp.Reward} security grant.");
        Popup.PopupEntity(Loc.GetString("security-grant-received", ("amount", ent.Comp.Reward)), ent, args.Actor);
    }

    protected virtual bool TryClaimGrant(Entity<AntagSummonerComponent> ent, EntityUid station) => false;
    // Arcane-Edit-End
}

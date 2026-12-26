using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Server.GameTicking;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Arcane.Server.ReadyManifest;

public sealed partial class RoundstartJobsSystem
{
    private static readonly TimeSpan OfferLifetime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan OfferSweepInterval = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<NetUserId, RoundstartJobOfferEui> _offerWindows = new();
    private TimeSpan _nextOfferSweep;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.RealTime;
        if (now < _nextOfferSweep)
            return;

        _nextOfferSweep = now + OfferSweepInterval;
        if (GetRoster() is not { Offers.Count: > 0 } roster)
            return;

        foreach (var (id, offer) in roster.Offers.Where(entry => entry.Value.Deadline <= now).ToArray())
            EndOffer(id, offer, "timed-out", "roundstart-jobs-admin-timeout", "roundstart-jobs-player-timeout");
    }

    private string JobName(ProtoId<JobPrototype> job) =>
        _prototypes.TryIndex(job, out var definition) ? definition.LocalizedName : job.Id;

    private void OpenOfferWindow(ICommonSession player, RoundstartJobOffer offer)
    {
        if (_offerWindows.ContainsKey(player.UserId))
            return;

        var window = new RoundstartJobOfferEui(this, offer, _timing);
        _offerWindows.Add(player.UserId, window);
        _euis.OpenEui(window, player);
        window.StateDirty();
    }

    private void OnOfferPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        Refresh();
        var player = ev.PlayerSession;
        if (LockReason == RosterLockReason.None && GetRoster()?.Offers.TryGetValue(player.UserId, out var offer) == true
            && offer.Deadline > _timing.RealTime)
            OpenOfferWindow(player, offer);
    }

    internal void OnOfferWindowClosed(ICommonSession player, RoundstartJobOfferEui window)
    {
        if (_offerWindows.TryGetValue(player.UserId, out var current) && current == window)
            _offerWindows.Remove(player.UserId);
    }

    private void CloseOfferWindow(NetUserId player)
    {
        if (_offerWindows.Remove(player, out var window))
            window.Close();
    }

    internal void AnswerOffer(ICommonSession player, long order, bool accept)
    {
        var id = player.UserId;
        if (GetRoster() is not { } roster || !roster.Offers.TryGetValue(id, out var offer)
            || offer.Reservation.Order != order || !TryGetLobbyPlayer(id, out var active) || active != player)
            return;

        if (_timing.RealTime >= offer.Deadline)
        {
            EndOffer(id, offer, "timed-out", "roundstart-jobs-admin-timeout", "roundstart-jobs-player-timeout");
            return;
        }

        if (!accept)
        {
            EndOffer(id, offer, "declined", "roundstart-jobs-admin-declined", "roundstart-jobs-player-declined");
            return;
        }

        if (LockReason != RosterLockReason.None)
            return;

        if (GetRoleEligibilityFailure(player, offer.Reservation.Job) is { } reason)
        {
            EndOffer(id, offer, $"offer-invalid ({reason})", "roundstart-jobs-admin-invalid", reason == PreferencesLoading
                ? "roundstart-jobs-preferences-loading" : "roundstart-jobs-invalid");
            return;
        }

        _ticker.ToggleReady(player, true);
        if (!_ticker.PlayerGameStatuses.TryGetValue(id, out var status) || status != PlayerGameStatus.ReadyToPlay)
        {
            EndOffer(id, offer, "offer-invalid (not-ready)", "roundstart-jobs-admin-invalid", "roundstart-jobs-invalid");
            return;
        }

        var reservation = offer.Reservation;
        roster.Reservations[id] = reservation;
        EndOffer(id, offer, "accepted", "roundstart-jobs-admin-accepted", "roundstart-jobs-player-accepted");
    }

    private void EndOffer(NetUserId id, RoundstartJobOffer offer, string result, string adminKey,
        string? playerKey = null)
    {
        if (GetRoster() is not { } roster || !roster.Offers.Remove(id))
            return;

        var reservation = offer.Reservation;
        CloseOfferWindow(id);
        var assignedJob = roster.Reservations.TryGetValue(id, out var accepted) ? accepted.Job.Id : null;
        Audit(new AuditParticipant(reservation.AdminName, reservation.AdminId.UserId),
            new AuditParticipant(reservation.Name, id.UserId), reservation.Job.Id, assignedJob, result);

        var name = JobName(reservation.Job);
        if (playerKey is not null && TryGetLobbyPlayer(id, out var player))
            _chat.DispatchServerMessage(player, Loc.GetString(playerKey, ("job", name)));

        var message = Loc.GetString(adminKey, ("player", reservation.Name), ("job", name), ("admin", reservation.AdminName),
            ("seconds", (int) OfferLifetime.TotalSeconds));
        var wrapped = Loc.GetString("chat-manager-send-admin-chat-wrap-message",
            ("adminChannelName", Loc.GetString("chat-manager-admin-channel-name")),
            ("playerName", Loc.GetString("roundstart-jobs-title")), ("message", FormattedMessage.EscapeText(message)));
        _chat.ChatMessageToMany(ChatChannel.AdminChat, message, wrapped, EntityUid.Invalid, false, false,
            _admins.ActiveAdmins.Select(admin => admin.Channel));
        RefreshAssignments();
    }

    private void ClearOffers()
    {
        if (GetRoster() is { } roster)
        {
            foreach (var (id, offer) in roster.Offers.ToArray())
                EndOffer(id, offer, "offer-closed-round-transition", "roundstart-jobs-admin-round-started");
        }

        foreach (var id in _offerWindows.Keys.ToArray())
            CloseOfferWindow(id);
    }
}

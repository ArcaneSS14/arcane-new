// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Shared.Polls;
using Content.Server.Database;
using Robust.Server.Player;
// Arcane-Start
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;
// Arcane-End

namespace Content.Goobstation.Server.Polls;

public sealed partial class PollManager : IPostInjectInit
{
    [Dependency] private IServerDbManager _db = null!;
    [Dependency] private IPlayerManager _playerManager = null!;
    [Dependency] private INetManager _net = null!;
    // Arcane-Start
    [Dependency] private IGameTiming _timing = null!;
    [Dependency] private ILogManager _logManager = null!;

    private static readonly TimeSpan PollRequestCooldown = TimeSpan.FromSeconds(1);
    private readonly Dictionary<NetUserId, TimeSpan> _lastReadRequest = new();
    private readonly Dictionary<NetUserId, TimeSpan> _lastVoteRequest = new();
    private ISawmill _sawmill = default!;
    // Arcane-End

    private readonly Dictionary<int, Poll> _cachedPolls = [];
    private readonly object _cacheLock = new();
    public event Action<INetChannel, IReadOnlyList<PollData>>? PollsSent; // Arcane

    public async Task<PollData?> CreatePoll(
        string title,
        string description,
        List<string> options,
        DateTime? endTime,
        bool allowMultipleChoices,
        NetUserId? creatorId = null)
    {
        var poll = new Poll
        {
            Title = title,
            Description = description,
            StartTime = DateTime.UtcNow,
            EndTime = endTime,
            Active = true,
            AllowMultipleChoices = allowMultipleChoices,
            CreatedById = creatorId?.UserId,
            CreatedAt = DateTime.UtcNow,
            Options = []
        };

        for (var i = 0; i < options.Count; i++)
        {
            poll.Options.Add(new PollOption
            {
                OptionText = options[i],
                DisplayOrder = i
            });
        }

        var pollId = await _db.CreatePollAsync(poll);
        poll.Id = pollId;

        lock (_cacheLock)
            _cachedPolls[pollId] = poll;

        var pollData = await ConvertToPollData(poll);

        if (pollData != null)
            BroadcastPollUpdate(pollData);

        return pollData;
    }

    public async Task<List<PollData>> GetActivePolls()
    {
        var polls = await _db.GetAllPollsAsync();
        var pollData = new List<PollData>();

        // Arcane-Start
        if (polls.Count == 0)
            return pollData;
        var seenCounts = await _db.GetPollSeenCountsAsync(polls.Select(poll => poll.Id).ToArray());
        // Arcane-End

        // Arcane-Start: keep lightweight in-memory cache fresh for non-blocking tab completion
        lock (_cacheLock)
        {
            _cachedPolls.Clear();
            foreach (var poll in polls)
                _cachedPolls[poll.Id] = poll;
        }
        // Arcane-End

        foreach (var poll in polls)
        {
            var data = await ConvertToPollData(poll, seenCounts.GetValueOrDefault(poll.Id)); // Arcane-Edit
            if (data != null)
                pollData.Add(data);
        }

        return pollData;
    }

    public async Task<PollData?> GetPoll(int pollId)
    {
        var poll = await _db.GetPollAsync(pollId);
        return poll != null ? await ConvertToPollData(poll) : null;
    }

    public async Task<(bool success, string? error, PollData? poll)> CastVote(int pollId, int optionId, NetUserId userId)
    {
        var poll = await _db.GetPollAsync(pollId);

        if (poll == null)
            return (false, "Poll not found", null);

        if (!poll.Active)
            return (false, "Poll is not active", null);

        if (poll.EndTime < DateTime.UtcNow)
            return (false, "Poll has ended", null);

        if (!poll.Options.Any(o => o.Id == optionId))
            return (false, "Invalid option", null);

        var success = await _db.AddPollVoteAsync(pollId, optionId, userId);

        if (!success)
            return (false, "Failed to cast vote", null);

        var updatedPoll = await GetPoll(pollId);
        return (true, null, updatedPoll);
    }

    public async Task<bool> RemoveVote(int pollId, int optionId, NetUserId userId)
    {
        return await _db.RemovePollVoteAsync(pollId, optionId, userId);
    }

    public async Task<List<PollVoteData>> GetPlayerVotes(int pollId, NetUserId userId)
    {
        var votes = await _db.GetPlayerVotesAsync(pollId, userId);
        return votes.ConvertAll(v => new PollVoteData
        {
            PollId = v.PollId,
            OptionId = v.PollOptionId,
            VotedAt = v.VotedAt
        });
    }

    public async Task ClosePoll(int pollId)
    {
        await _db.UpdatePollStatusAsync(pollId, false);

        lock (_cacheLock)
        {
            if (_cachedPolls.TryGetValue(pollId, out var poll))
                poll.Active = false;
        }

        var closeMsg = new MsgPollClosed { PollId = pollId };
        _net.ServerSendToAll(closeMsg);
    }

    private async Task<PollData?> ConvertToPollData(Poll poll, int? seenCount = null) // Arcane-Edit
    {
        var results = await _db.GetPollResultsAsync(poll.Id);

        string? creatorName = null;
        if (poll.CreatedBy != null)
        {
            var creatorRecord = await _db.GetPlayerRecordByUserId(new NetUserId(poll.CreatedBy.UserId), CancellationToken.None);
            creatorName = creatorRecord?.LastSeenUserName;
        }

        return new PollData
        {
            PollId = poll.Id,
            Title = poll.Title,
            Description = poll.Description,
            StartTime = poll.StartTime,
            EndTime = poll.EndTime,
            Active = poll.Active,
            AllowMultipleChoices = poll.AllowMultipleChoices,
            CreatedByName = creatorName,
            SeenCount = seenCount ?? await _db.GetPollSeenCountAsync(poll.Id), // Arcane-Edit
            Options = [.. poll.Options.OrderBy(o => o.DisplayOrder).Select(o => new PollOptionData
            {
                OptionId = o.Id,
                OptionText = o.OptionText,
                DisplayOrder = o.DisplayOrder,
                VoteCount = results.TryGetValue(o.Id, out var count) ? count : 0
            })]
        };
    }

    private void BroadcastPollUpdate(PollData poll)
    {
        var updateMsg = new MsgPollUpdated { Poll = poll };
        _net.ServerSendToAll(updateMsg);
    }

    // Arcane-Start: non-blocking snapshot for console completion and O(1) per-player cooldowns
    public List<(int Id, string Title)> GetCachedPollCompletions()
    {
        lock (_cacheLock)
        {
            var result = new List<(int Id, string Title)>(_cachedPolls.Count);
            foreach (var poll in _cachedPolls.Values)
            {
                if (poll.Active)
                    result.Add((poll.Id, poll.Title));
            }

            return result;
        }
    }

    internal bool TryConsumeReadCooldown(NetUserId userId)
    {
        var now = _timing.RealTime;
        if (_lastReadRequest.TryGetValue(userId, out var last) && now - last < PollRequestCooldown)
            return false;

        _lastReadRequest[userId] = now;
        return true;
    }

    private bool TryConsumeVoteCooldown(NetUserId userId)
    {
        var now = _timing.RealTime;
        if (_lastVoteRequest.TryGetValue(userId, out var last) && now - last < PollRequestCooldown)
            return false;

        _lastVoteRequest[userId] = now;
        return true;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _lastReadRequest.Remove(args.Session.UserId);
        _lastVoteRequest.Remove(args.Session.UserId);
    }
    // Arcane-End

    private async void OnRequestActivePolls(MsgRequestActivePolls msg)
    {
        // Arcane-Start: rate-limit DB queries and catch async void exceptions
        if (!TryConsumeReadCooldown(msg.MsgChannel.UserId))
            return;

        try
        {
            var polls = await GetActivePolls();
            var seen = _playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session)
                ? await _db.GetSeenPollIdsAsync(session.UserId) : new HashSet<int>();
            var response = new MsgActivePollsResponse { Polls = polls, SeenPollIds = seen.ToList() };
            PollsSent?.Invoke(msg.MsgChannel, polls);
            if (msg.MsgChannel.IsConnected)
                _net.ServerSendMessage(response, msg.MsgChannel);
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Error handling MsgRequestActivePolls for {msg.MsgChannel.UserId}: {ex}");
        }
        // Arcane-End
    }

    private async void OnRequestPollDetails(MsgRequestPollDetails msg)
    {
        // Arcane-Start: rate-limit DB queries and catch async void exceptions
        if (!TryConsumeReadCooldown(msg.MsgChannel.UserId))
            return;

        try
        {
            var poll = await GetPoll(msg.PollId);
            var playerVotes = new List<PollVoteData>();

            if (_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session) && session.UserId != default)
                playerVotes = await GetPlayerVotes(msg.PollId, session.UserId);

            var response = new MsgPollDetailsResponse
            {
                Poll = poll,
                PlayerVotes = playerVotes
            };

            if (msg.MsgChannel.IsConnected)
                _net.ServerSendMessage(response, msg.MsgChannel);
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Error handling MsgRequestPollDetails for {msg.MsgChannel.UserId}: {ex}");
        }
        // Arcane-End
    }

    private async void OnCastVote(MsgCastPollVote msg)
    {
        // Arcane-Start: rate-limit vote writes/broadcasts and catch async void exceptions
        if (!_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session) || session.UserId == default)
        {
            SendVoteResponse(false, "Not logged in", null, msg.MsgChannel);
            return;
        }

        if (!TryConsumeVoteCooldown(session.UserId))
            return;

        try
        {
            var (success, error, updatedPoll) = await CastVote(msg.PollId, msg.OptionId, session.UserId);
            if (msg.MsgChannel.IsConnected)
                SendVoteResponse(success, error, updatedPoll, msg.MsgChannel);

            if (success && updatedPoll != null)
                BroadcastPollUpdate(updatedPoll);
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Error handling MsgCastPollVote for {session.UserId}: {ex}");
        }
        // Arcane-End
    }

    private async void OnRemoveVote(MsgRemovePollVote msg)
    {
        // Arcane-Start: rate-limit vote writes/broadcasts and catch async void exceptions
        if (!_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session) || session.UserId == default)
        {
            SendVoteResponse(false, "Not logged in", null, msg.MsgChannel);
            return;
        }

        if (!TryConsumeVoteCooldown(session.UserId))
            return;

        try
        {
            var success = await RemoveVote(msg.PollId, msg.OptionId, session.UserId);
            var updatedPoll = success ? await GetPoll(msg.PollId) : null;

            if (msg.MsgChannel.IsConnected)
                SendVoteResponse(success, success ? null : "Failed to remove vote", updatedPoll, msg.MsgChannel);

            if (success && updatedPoll != null)
                BroadcastPollUpdate(updatedPoll);
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Error handling MsgRemovePollVote for {session.UserId}: {ex}");
        }
        // Arcane-End
    }

    private void SendVoteResponse(bool success, string? error, PollData? poll, INetChannel channel)
    {
        var response = new MsgPollVoteResponse
        {
            Success = success,
            ErrorMessage = error,
            UpdatedPoll = poll
        };

        _net.ServerSendMessage(response, channel);
    }

    void IPostInjectInit.PostInject()
    {
        // Arcane-Start
        _sawmill = _logManager.GetSawmill("polls");
        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
        // Arcane-End
        _net.RegisterNetMessage<MsgRequestActivePolls>(OnRequestActivePolls);
        _net.RegisterNetMessage<MsgActivePollsResponse>();
        _net.RegisterNetMessage<MsgRequestPollDetails>(OnRequestPollDetails);
        _net.RegisterNetMessage<MsgPollDetailsResponse>();
        _net.RegisterNetMessage<MsgCastPollVote>(OnCastVote);
        _net.RegisterNetMessage<MsgRemovePollVote>(OnRemoveVote);
        _net.RegisterNetMessage<MsgPollVoteResponse>();
        _net.RegisterNetMessage<MsgPollUpdated>();
        _net.RegisterNetMessage<MsgPollClosed>();
    }
}

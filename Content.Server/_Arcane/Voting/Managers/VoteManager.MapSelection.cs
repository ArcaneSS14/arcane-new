using System.Linq;
using Content.Server.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Voting;

namespace Content.Server.Voting.Managers;

public sealed partial class VoteManager
{
    private readonly LobbyVoteWeights _mapVoteWeights = new();
    private readonly LobbyVoteWeights _presetVoteWeights = new();
    private int? _automaticLobbyRound;
    private int? _pendingMapRound;

    public void StartLobbyVotes()
    {
        var ticker = _entityManager.System<ServerGameTicker>();
        if (!ticker.CanUpdateMap() || ticker.LobbyRoundStartTime == null || _automaticLobbyRound == ticker.RoundId)
            return;

        _automaticLobbyRound = ticker.RoundId;
        _pendingMapRound = ticker.RoundId;
        if (_lobbyPresetVote is not { } prior || prior.RoundId != ticker.RoundId)
            CreateStandardVote(null, StandardVoteType.Preset);
    }

    private void StartPendingMapVote()
    {
        if (_pendingMapRound is not { } expectedRound)
            return;

        var ticker = _entityManager.System<ServerGameTicker>();
        if (ticker.RoundId != expectedRound || !ticker.CanUpdateMap())
        {
            _pendingMapRound = null;
            return;
        }

        if (_lobbyPresetVote is { } preset && preset.RoundId == ticker.RoundId && !preset.Handle.Finished)
            return;

        _pendingMapRound = null;
        if (_lobbyMapVote is not { } map || map.RoundId != ticker.RoundId)
            CreateStandardVote(null, StandardVoteType.Map);
    }

    public void CommitPlayedLobbyVotes(int round, string? map, string? preset)
    {
        _mapVoteWeights.CommitPlayed(round, map);
        _presetVoteWeights.CommitPlayed(round, preset);
    }

    private static GameMapPrototype[] GetMapVoteCandidates(
        IEnumerable<GameMapPrototype> eligible,
        IReadOnlyCollection<string> recentMaps)
    {
        var maps = eligible.ToArray();
        if (recentMaps.Count == 0)
            return maps;

        var available = maps.Where(map => !recentMaps.Contains(map.ID)).ToArray();
        if (available.Length != 0)
            return available;

        // Only relax the exclusions when they would otherwise leave no ballot.
        var newest = recentMaps.Last();
        available = maps.Where(map => map.ID != newest).ToArray();
        return available.Length != 0 ? available : maps;
    }

    // A replacement in the same lobby reads the original weights, never its predecessor's votes.
    internal sealed class LobbyVoteWeights
    {
        private readonly Dictionary<string, long> _carryover = new(StringComparer.Ordinal);
        private (int Round, string Winner, Dictionary<string, long> Scores)? _pending;

        public long Get(string id) => _carryover.GetValueOrDefault(id);

        public Dictionary<string, long> Score(IReadOnlyList<string> ids, IReadOnlyList<int> fresh)
        {
            var scores = new Dictionary<string, long>(ids.Count, StringComparer.Ordinal);
            for (var i = 0; i < ids.Count; i++)
                scores.Add(ids[i], Get(ids[i]) + fresh[i]);
            return scores;
        }

        public void Stage(int round, string winner, Dictionary<string, long> scores)
        {
            _pending = (round, winner, scores);
        }

        public void CommitPlayed(int round, string? played)
        {
            if (_pending is not { } vote)
                return;

            _pending = null;
            if (vote.Round != round || vote.Winner != played)
                return;

            foreach (var (id, total) in vote.Scores)
            {
                if (id == played || total == 0)
                    _carryover.Remove(id);
                else
                    _carryover[id] = total;
            }
        }
    }
}

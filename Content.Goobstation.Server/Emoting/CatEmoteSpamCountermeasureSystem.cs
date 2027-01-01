// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Emoting;
using Content.Goobstation.Shared.Smites;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Speech;
using Robust.Shared.Random;

namespace Content.Goobstation.Server.Emoting;

// Now that's a mouthful
public sealed partial class CatEmoteSpamCountermeasureSystem : EntitySystem
{
    [Dependency] private ThunderstrikeSystem _thunderstrike = default!;
    [Dependency] private IRobustRandom _rand = default!;

    private const float ClearInterval = 20.0f;
    private const float PitchModulo = 0.08f;
    private const int LowerBound = 2; // Shoo away any shits with server vv from killing everyone on 1 emote

    [ViewVariables(VVAccess.ReadWrite)]
    private int _hardEmoteThreshold = 20;

    [ViewVariables(VVAccess.ReadWrite)]
    private int _softThresholdVariance = 10;

    [ViewVariables(VVAccess.ReadWrite)]
    private float _postSoftThresholdProbability = 0.08f;

    [ViewVariables(VVAccess.ReadWrite)]
    private float _softThresholdRefreshCooldown = 34f;

    [ViewVariables(VVAccess.ReadOnly)]
    // ReSharper disable once UnusedMember.Local
    private int SoftThreshold => GetSoftThreshold();

    private int? _softThreshold;

    /* // Arcane-Edit-Start
    /// <summary>
    /// Ash offenders on proc? Tell them what they should do?
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool DrasticMeasures = true;
    */ // Arcane-Edit-End

    [ViewVariables(VVAccess.ReadOnly)]
    private Dictionary<EntityUid, int> _meowTracker = [];
    private float _timeSinceLastClear = 0f;

    private float _timeSinceLastRefresh = 0f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpeechComponent, EmoteEvent>(OnEmoteEvent);
        SubscribeLocalEvent<SpeechComponent, EmoteSoundPitchShiftEvent>(OnGetPitchShiftEvent);
    }

    private void OnGetPitchShiftEvent(Entity<SpeechComponent> ent, ref EmoteSoundPitchShiftEvent ev)
    {
        var shift = GetCount(ent.Owner);
        ev.Pitch = shift * PitchModulo;
    }

    private int GetCount(EntityUid entity)
    {
        return _meowTracker.TryGetValue(entity, out var count) ? count : 0;
    }

    public override void Update(float frameTime)
    {
        _timeSinceLastClear += frameTime;
        _timeSinceLastRefresh += frameTime;

        if (_timeSinceLastClear >= ClearInterval)
        {
            _meowTracker.Clear();
            _timeSinceLastClear = 0f;
        }

        if (_timeSinceLastRefresh >= _softThresholdRefreshCooldown)
        {
            GetSoftThreshold(true);
            _timeSinceLastRefresh = 0f;
        }
    }

    private void OnEmoteEvent(Entity<SpeechComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.Category is EmoteCategory.Vocal && args.Voluntary)
            Add(ent.Owner);
    }

    private void Add(EntityUid uid)
    {
        if (!_meowTracker.TryGetValue(uid, out var count))
            count = 0;

        count++;
        _meowTracker[uid] = count;

        // Arcane-Edit-Start: Dispatch vocal emote punishment without hard/soft double trigger.
        if (count >= _hardEmoteThreshold)
            Smite(uid);
        else
            TrySoftThresholdSmite(uid, count);
        // Arcane-Edit-End
    }

    private void TrySoftThresholdSmite(EntityUid uid, int count)
    {
        // This here has a very funny emergent possibility of getting changed FOR THE BEST mid-emote and smiting people
        var soft = GetSoftThreshold();

        if (count < soft)
            return;

        // This is ground control to major tom
        var steps = count - soft;
        // By default, this is 8% per step over. 10 over soft threshold is 80%.
        var chance = steps*_postSoftThresholdProbability;

        if (_rand.Prob(chance))
            Smite(uid); // Arcane-Edit: Smite(uid, false) > Smite(uid)
    }

    private int GetSoftThreshold(bool refresh = false)
    {
        if (_softThreshold == null || refresh)
            _softThreshold = Math.Max(LowerBound, _hardEmoteThreshold * 3 / 4 - _rand.Next(0, _softThresholdVariance));

        return _softThreshold.Value;
    }

    // Arcane-Edit-Start
    private void Smite(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp(uid, out TransformComponent? xform))
            return;

        _thunderstrike.CreateLighting(xform.Coordinates);
        var ev = new VocalEmoteSpamPunishmentEvent(uid);
        RaiseLocalEvent(ref ev);
    }
    // Arcane-Edit-End
}

// Arcane-Start
/// <summary>
/// A voluntary vocal emote has triggered the existing spam punishment.
/// </summary>
[ByRefEvent]
public readonly record struct VocalEmoteSpamPunishmentEvent(EntityUid Target);
// Arcane-End

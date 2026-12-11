using Content.Arcane.Shared.ReadyManifest;
using Content.Shared.Roles;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.ReadyManifest;

/// <summary>
/// Shows a private, time-limited job offer without changing readiness until the server confirms the answer.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class RoundstartJobOfferWindow : DefaultWindow
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private TimeSpan? _deadline;
    private int _seconds = -1;
    private bool _answered;

    public event Action<bool>? Answered;

    public RoundstartJobOfferWindow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        Accept.OnPressed += _ => Answer(true);
        Decline.OnPressed += _ => Answer(false);
    }

    public void ShowOffer(RoundstartJobOfferState offer)
    {
        var job = _prototypes.TryIndex<JobPrototype>(offer.Job, out var prototype) ? prototype.LocalizedName : offer.Job.Id;
        var message = new FormattedMessage();
        message.AddText(Loc.GetString("roundstart-jobs-offer-message", ("job", job), ("admin", offer.AdminName)));
        Message.SetMessage(message);
        _deadline = _timing.RealTime + offer.Remaining;
        UpdateTimer();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        if (_deadline is not { } deadline)
            return;

        var seconds = (int) Math.Ceiling(Math.Max(0, (deadline - _timing.RealTime).TotalSeconds));
        if (seconds == _seconds)
            return;

        _seconds = seconds;
        Remaining.Text = Loc.GetString("roundstart-jobs-offer-seconds", ("seconds", seconds));
        Accept.Disabled = Decline.Disabled = _answered || seconds == 0;
    }

    private void Answer(bool accept)
    {
        if (_answered || _deadline is not { } deadline || _timing.RealTime >= deadline)
            return;

        _answered = true;
        Accept.Disabled = Decline.Disabled = true;
        Answered?.Invoke(accept);
    }
}

using Content.Arcane.Shared.ReadyManifest;
using Content.Server.EUI;
using Content.Shared.Eui;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// One recipient-specific offer. A replaced window cannot confirm a newer offer.
/// </summary>
public sealed class RoundstartJobOfferEui(RoundstartJobsSystem system, RoundstartJobOffer offer, IGameTiming timing) : BaseEui
{
    public override EuiStateBase GetNewState() =>
        new RoundstartJobOfferState(offer.Reservation.Job, offer.Reservation.AdminName, offer.Deadline - timing.RealTime);

    public override void HandleMessage(EuiMessageBase message)
    {
        switch (message)
        {
            case RoundstartJobOfferDecision decision:
                system.AnswerOffer(Player, offer.Reservation.Order, decision.Accept);
                break;
            case CloseEuiMessage:
                system.AnswerOffer(Player, offer.Reservation.Order, false);
                if (!IsShutDown)
                    Close();
                break;
            default:
                base.HandleMessage(message);
                break;
        }
    }

    public override void Closed() => system.OnOfferWindowClosed(Player, this);
}

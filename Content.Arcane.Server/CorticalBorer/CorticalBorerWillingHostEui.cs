using Content.Server.EUI;
using Content.Arcane.Shared.CorticalBorer;
using Content.Shared.Eui;
using Content.Arcane.Shared.CorticalBorer.Components;

namespace Content.Arcane.Server.CorticalBorer;

public sealed class CorticalBorerWillingHostEui(
    Entity<CorticalBorerComponent> borer,
    EntityUid host,
    EntityUid? hostMind,
    CorticalBorerSystem system) : BaseEui
{
    public override void HandleMessage(EuiMessageBase msg)
    {
        if (!system.IsCurrentWillingHostRequest(borer.Owner, this))
            return;

        base.HandleMessage(msg);
        if (msg is not CorticalBorerWillingHostChoiceMessage choice)
            return;

        system.HandleWillingHostChoice(borer, host, hostMind, this, choice.Accepted);
        Close();
    }

    public override void Closed() => system.OnWillingHostRequestClosed(borer.Owner, this);
}

using Content.Server.EUI;
using Content.Arcane.Shared.CorticalBorer;
using Content.Shared.Eui;
using Content.Arcane.Shared.CorticalBorer.Components;

namespace Content.Arcane.Server.CorticalBorer;

public sealed class CorticalBorerWillingHostEui(
    Entity<CorticalBorerComponent> borer,
    EntityUid host,
    CorticalBorerSystem system) : BaseEui
{
    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is not CorticalBorerWillingHostChoiceMessage choice)
            return;

        if (Player.AttachedEntity != host)
        {
            Close();
            return;
        }

        system.HandleWillingHostChoice(borer, host, choice.Accepted);
        Close();
    }
}

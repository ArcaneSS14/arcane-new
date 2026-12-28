using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Arcane.Server.Administration.Commands;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class PacifismBanCommand : PunishmentBanCommand
{
    public override string Command => "pacifyban";
    protected override BanType Type => BanType.Pacifism;
}

using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Arcane.Server.Administration.Commands;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class HardPacifismBanCommand : PunishmentBanCommand
{
    public override string Command => "hardpacifyban";
    protected override BanType Type => BanType.HardPacifism;
}

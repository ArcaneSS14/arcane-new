using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Arcane.Server.Administration.Commands;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class DClassBanCommand : PunishmentBanCommand
{
    public override string Command => "dclassban";
    protected override BanType Type => BanType.DClass;
}

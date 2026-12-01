// Arcane-Start
using System.Linq;
using Content.Server.Store.Systems;
using Content.Server.Traitor.Uplink;
using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Content.Shared.Store.Components;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed partial class UplinkBalanceTest : GameTest
{
    private static readonly EntProtoId OrdinaryUplink = "BaseUplinkRadio";
    private static readonly EntProtoId NukeOpsUplink = "BaseUplinkRadio225TC";
    private static readonly EntProtoId Buyer = "MobHuman";
}
// Arcane-End

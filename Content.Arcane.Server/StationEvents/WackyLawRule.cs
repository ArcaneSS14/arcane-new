using System.Linq;
using Content.Arcane.Server.StationGoal;
using Content.Server.Fax;
using Content.Server.StationEvents.Events;
using Content.Shared.Dataset;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking.Components;
using Content.Shared.Paper;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Arcane.Server.StationEvents;

public sealed partial class WackyLawRule : StationEventSystem<WackyLawComponent>
{
    [Dependency] private FaxSystem _fax = default!;

    protected override void Started(Entity<WackyLawComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        if (!Station.TryGetRandomStation<StationEventEligibleComponent>(out var station))
            return;

        var laws = ProtoMan.Index(ent.Comp1.LawsDataset).Values;
        var departments = ProtoMan.Index(ent.Comp1.DepartmentDataset).Values;
        if (laws.Count == 0 || departments.Count == 0)
            return;

        var law = RobustRandom.Pick(laws).Split('|', 2);
        var item = string.Empty;
        if (law.Length == 2 && ProtoMan.TryIndex<DatasetPrototype>(law[1], out var dataset))
        {
            // Drink names are literal text; item datasets must not print obsolete prototype IDs.
            var values = ent.Comp1.LiteralDatasets.Contains(dataset.ID)
                ? dataset.Values.ToList()
                : dataset.Values.Where(value => ProtoMan.HasIndex<EntityPrototype>(value)).ToList();
            if (values.Count == 0)
                return;
            var selected = RobustRandom.Pick(values);
            item = ProtoMan.TryIndex<EntityPrototype>(selected, out var prototype) ? prototype.Name : selected;
        }

        var department = RobustRandom.Pick(departments);
        var departmentName = department == "All" ? Loc.GetString("wacky-law-department-all")
            : ProtoMan.TryIndex<DepartmentPrototype>(department, out var departmentPrototype)
                ? Loc.GetString(departmentPrototype.Name) : department;
        var content = Loc.GetString(law[0], ("station", Name(station.Value)),
            ("item", item), ("department", departmentName));
        var printout = new FaxPrintout(content, Loc.GetString("wacky-law-document-title"),
            prototypeId: "PaperOffice", stampState: "paper_stamp-centcom",
            stampedBy: [new StampDisplayInfo
            {
                StampedName = Loc.GetString("stamp-component-stamped-name-centcom"),
                StampedColor = Color.Green,
            }], locked: true);

        var query = EntityQueryEnumerator<StationGoalReceiverComponent, FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var receiver, out var fax))
        {
            if (receiver.AllStations || Station.GetOwningStation(uid) == station.Value.Owner)
                _fax.Receive(uid, printout, null, fax);
        }
    }
}

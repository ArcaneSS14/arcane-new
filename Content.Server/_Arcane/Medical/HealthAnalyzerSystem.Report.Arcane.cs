using System.Linq;
using System.Text;
using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Goobstation.Shared.Disease.Components;
using Content.Medical.Common.Traumas;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Server.Medical.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Paper;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    private static readonly EntProtoId ReportPaperPrototype = "Paper";
    private static readonly TimeSpan ReportPrintDelay = TimeSpan.FromSeconds(5);

    [Dependency] private ActionBlockerSystem _reportBlocker = default!;
    [Dependency] private SharedHandsSystem _reportHands = default!;
    [Dependency] private SharedInteractionSystem _reportInteraction = default!;
    [Dependency] private PaperSystem _reportPaper = default!;
    [Dependency] private MetaDataSystem _reportMetadata = default!;
    [Dependency] private DamageableSystem _reportDamage = default!;
    [Dependency] private TraumaSystem _reportTrauma = default!;

    [SubscribeLocalEvent]
    private void OnPrintReport(Entity<HealthAnalyzerComponent> analyzer, ref HealthAnalyzerPrintReportMessage args)
    {
        var user = args.Actor;
        var coolingDown = _timing.CurTime < analyzer.Comp.NextReportPrint;
        if (args.UiKey is not HealthAnalyzerUiKey.Key ||
            !_uiSystem.IsUiOpen(analyzer.Owner, HealthAnalyzerUiKey.Key, user) ||
            (coolingDown && analyzer.Comp.ReportCooldownNotified) ||
            !_reportHands.IsHolding(user, analyzer.Owner) ||
            !_reportBlocker.CanInteract(user, analyzer.Owner) ||
            !_reportBlocker.CanUseHeldEntity(user, analyzer.Owner) ||
            !_toggle.IsActivated(analyzer.Owner) ||
            analyzer.Comp.ScannedEntity is not { } target ||
            TerminatingOrDeleted(target) || !HasComp<DamageableComponent>(target) ||
            (analyzer.Comp.MaxScanRange is { } range && !_transformSystem.InRange(analyzer.Owner, target, range)) ||
            !_reportInteraction.IsAccessible(user, target) ||
            !_reportInteraction.InRangeUnobstructed(user, target, analyzer.Comp.MaxScanRange ?? 0) ||
            !_cell.HasDrawCharge(analyzer.Owner, user: user))
            return;

        if (coolingDown)
        {
            analyzer.Comp.ReportCooldownNotified = true;
            _popupSystem.PopupCursor(Loc.GetString("health-analyzer-report-print-cooldown"), user);
            return;
        }

        if (!_cell.TryUseActivatableCharge(analyzer.Owner, user: user))
            return;

        analyzer.Comp.NextReportPrint = _timing.CurTime + ReportPrintDelay;
        analyzer.Comp.ReportCooldownNotified = false;
        var state = GetHealthAnalyzerUiState((EntityUid?) target, null);
        var report = BuildReport(target, state);
        var paper = SpawnAtPosition(ReportPaperPrototype, Transform(user).Coordinates);
        _reportMetadata.SetEntityName(paper, Loc.GetString("health-analyzer-report-title"));
        _reportPaper.SetContent(paper, report);
        _reportHands.PickupOrDrop(user, paper);
    }

    /// <summary>
    /// Produces a full server-side snapshot, independent of the selected body part.
    /// </summary>
    private string BuildReport(EntityUid target, HealthAnalyzerUiState state)
    {
        var partDamageByEntity = new Dictionary<EntityUid, DamageSpecifier>();
        var diagnostics = new HealthAnalyzerPopulateEvent { PartDiagnosticDamage = partDamageByEntity };
        RaiseLocalEvent(target, ref diagnostics);
        var damage = diagnostics.DiagnosticDamage ?? _reportDamage.GetAllDamage(target);
        var unknown = Loc.GetString("health-analyzer-window-entity-unknown-value-text");
        var report = new StringBuilder();
        AppendReportHeading(report, "health-analyzer-report-title");
        AppendReportLine(report, Loc.GetString("health-analyzer-report-patient",
            ("name", Identity.Name(target, EntityManager).ReplaceLineEndings(" "))));
        AppendReportLine(report, Loc.GetString("health-analyzer-report-species", ("species",
            TryComp<HumanoidProfileComponent>(target, out var humanoid)
                ? Loc.GetString(ProtoMan.Index(humanoid.Species).Name)
                : Loc.GetString("health-analyzer-window-entity-unknown-species-text"))));

        var status = TryComp<MobStateComponent>(target, out var mob) ? mob.CurrentState : (MobState?) null;
        var statusText = Loc.GetString(status switch
        {
            MobState.Alive => "health-analyzer-window-entity-alive-text",
            MobState.Dead => "health-analyzer-window-entity-dead-text",
            MobState.SoftCrit or MobState.Critical => "health-analyzer-window-entity-critical-text",
            _ => "health-analyzer-window-entity-unknown-text",
        });
        AppendReportVital(report, "health-analyzer-window-entity-status-text", statusText);
        AppendReportVital(report, "health-analyzer-window-entity-temperature-text", float.IsFinite(state.Temperature)
            ? $"{state.Temperature - Atmospherics.T0C:F1} °C ({state.Temperature:F1} K)" : unknown);
        AppendReportVital(report, "health-analyzer-window-entity-blood-level-text", float.IsFinite(state.BloodLevel)
            ? $"{state.BloodLevel * 100:F1} %" : unknown);
        AppendReportLine(report, Loc.GetString("health-analyzer-report-pulse", ("value", diagnostics.Pulse ?? unknown)));
        AppendReportVital(report, "health-analyzer-window-entity-damage-total-text", damage.GetTotal().ToString());
        AppendReportVital(report, "health-analyzer-window-entity-damage-vital-text", state.VitalDamage.ToString());

        report.AppendLine();
        AppendReportHeading(report, "health-analyzer-report-conditions");
        var hasConditions = state.Unrevivable == true;
        if (hasConditions)
            AppendReportCondition(report, Loc.GetString("health-analyzer-window-entity-unrevivable-text"));

        if (state.Bleeding.Count > 0)
        {
            AppendReportCondition(report, Loc.GetString("health-analyzer-window-entity-bleeding-text"));
            hasConditions = true;
        }

        if (float.IsFinite(state.BloodLevel) && TryComp<BloodstreamComponent>(target, out var bloodstream)
            && state.BloodLevel < bloodstream.BloodlossThreshold)
        {
            AppendReportLine(report, Loc.GetString("health-analyzer-report-low-blood"));
            hasConditions = true;
        }

        if (TryComp<BlindableComponent>(target, out var blindable) && blindable.IsBlind)
        {
            AppendReportCondition(report, Loc.GetString("health-analyzer-window-entity-blind-text"));
            hasConditions = true;
        }

        foreach (var condition in diagnostics.Conditions)
        {
            AppendReportCondition(report, condition);
            hasConditions = true;
        }

        if (TryComp<DiseaseCarrierComponent>(target, out var carrier))
        {
            foreach (var diseaseUid in carrier.Diseases.ContainedEntities)
            {
                if (!TryComp<DiseaseComponent>(diseaseUid, out var disease))
                    continue;

                AppendReportLine(report, Loc.GetString("health-analyzer-window-disease-type-text", ("type", disease.Genotype)));
                AppendReportLine(report, "  " + Loc.GetString("health-analyzer-window-disease-progress-text",
                    ("progress", disease.InfectionProgress)));
                AppendReportLine(report, "  " + Loc.GetString("health-analyzer-window-immunity-progress-text",
                    ("progress", disease.ImmunityProgress)));
                hasConditions = true;
            }
        }

        if (!hasConditions)
            AppendReportLine(report, Loc.GetString("health-analyzer-report-none"));

        report.AppendLine();
        AppendReportHeading(report, "health-analyzer-report-damage");
        AppendDamageReport(report, damage);

        report.AppendLine();
        AppendReportHeading(report, "health-analyzer-report-parts");
        AppendBodyReport(report, target, state, partDamageByEntity);

        report.AppendLine();
        AppendReportHeading(report, "health-analyzer-report-organs");
        var hasOrgans = false;
        foreach (var organ in _body.GetInternalOrgans(target))
        {
            hasOrgans = true;
            var name = ReportOrganName(organ.Owner);
            var capacity = organ.Comp.IntegrityCap == 0 ? unknown :
                $"{100 * organ.Comp.OrganIntegrity / organ.Comp.IntegrityCap}%";
            AppendReportLine(report, Loc.GetString("health-analyzer-report-organ", ("name", name), ("capacity", capacity)));
            AppendReportLine(report, "  " + Loc.GetString($"condition-organ-damage-{organ.Comp.OrganSeverity}", ("organ", name)));
            if (HasComp<RottingComponent>(organ.Owner))
                AppendReportLine(report, "  " + Loc.GetString("condition-organ-rotting", ("organ", name)));
        }

        if (!hasOrgans)
            AppendReportLine(report, Loc.GetString("health-analyzer-report-none"));

        report.AppendLine();
        AppendReportHeading(report, "health-analyzer-report-chemicals");
        var hasSolutions = false;
        if (TryComp<BloodstreamComponent>(target, out var blood) &&
            _solutionContainerSystem.ResolveSolution(target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution))
        {
            AppendSolutionReport(report, Loc.GetString("health-analyzer-report-blood"), solution);
            hasSolutions = true;
        }

        foreach (var stomach in _body.GetOrgans<StomachComponent>(target))
        {
            if (!_solutionContainerSystem.ResolveSolution(stomach.Owner, StomachSystem.DefaultSolutionName,
                    ref stomach.Comp.Solution, out var contents))
                continue;

            AppendSolutionReport(report, ReportOrganName(stomach.Owner), contents);
            hasSolutions = true;
        }

        if (!hasSolutions)
            AppendReportLine(report, Loc.GetString("health-analyzer-report-none"));

        return report.ToString();
    }

    private string ReportOrganName(EntityUid organ) =>
        _body.GetCategory(organ) is { } category &&
        ProtoMan.TryIndex(category, out var prototype) &&
        Loc.TryGetString(prototype.NameLoc, out var name)
            ? name
            : Name(organ).ReplaceLineEndings(" ");

    private void AppendDamageReport(StringBuilder report, DamageSpecifier damage)
    {
        var types = damage.DamageDict.Where(entry => entry.Value > 0)
            .OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key.Id, StringComparer.Ordinal).ToArray();
        var groupedTypes = new HashSet<ProtoId<DamageTypePrototype>>();
        var hasDamage = false;
        foreach (var (group, amount) in damage.GetDamagePerGroup(ProtoMan).OrderByDescending(entry => entry.Value)
                     .ThenBy(entry => entry.Key.Id, StringComparer.Ordinal))
        {
            if (amount <= 0 || !ProtoMan.TryIndex(group, out var groupPrototype))
                continue;

            hasDamage = true;
            AppendReportLine(report, Loc.GetString("health-analyzer-window-damage-group-text",
                ("damageGroup", groupPrototype.LocalizedName), ("amount", amount)));

            foreach (var (type, quantity) in types)
            {
                if (!groupPrototype.DamageTypes.Contains(type))
                    continue;

                groupedTypes.Add(type);
                AppendReportLine(report, "  " + Loc.GetString("health-analyzer-window-damage-type-text",
                    ("damageType", DamageTypeName(type)), ("amount", quantity)));
            }
        }

        foreach (var (type, amount) in types)
        {
            if (groupedTypes.Contains(type))
                continue;

            hasDamage = true;
            AppendReportLine(report, Loc.GetString("health-analyzer-window-damage-type-text",
                ("damageType", DamageTypeName(type)), ("amount", amount)));
        }

        if (!hasDamage)
            AppendReportLine(report, Loc.GetString("health-analyzer-report-none"));
    }

    private void AppendBodyReport(StringBuilder report, EntityUid target, HealthAnalyzerUiState state,
        IReadOnlyDictionary<EntityUid, DamageSpecifier> partDamageByEntity)
    {
        if (!HasComp<BodyComponent>(target) || state.Body is not { Count: > 0 } parts)
        {
            AppendReportLine(report, Loc.GetString("health-analyzer-report-none"));
            return;
        }

        foreach (var (category, severity) in parts)
        {
            var name = ProtoMan.TryIndex(category, out var prototype) ? prototype.Name : category.ToString();
            var severityText = FormatReportSeverity(severity.ToString());
            AppendReportLine(report, Loc.GetString("health-analyzer-report-part", ("name", name), ("severity", severityText)));
            if (state.Bleeding.Contains(category))
                AppendReportLine(report, "  " + Loc.GetString("health-analyzer-report-bleeding"));

            if (_body.GetOrgan(target, category) is not { } organ ||
                !TryComp<WoundableComponent>(organ, out var woundable))
                continue;

            foreach (var wound in _wound.GetWoundableWounds((organ, woundable)))
            {
                AppendReportLine(report, "  " + Loc.GetString("health-analyzer-report-wound",
                    ("type", DamageTypeName(wound.Comp.DamageType)),
                    ("severity", FormatReportSeverity(wound.Comp.WoundSeverity.ToString())),
                    ("points", wound.Comp.WoundSeverityPoint)));
            }

            var partDamage = partDamageByEntity.GetValueOrDefault(organ) ?? _reportDamage.GetAllDamage(organ);
            foreach (var (damageType, amount) in partDamage.DamageDict.OrderByDescending(entry => entry.Value))
            {
                if (amount <= 0)
                    continue;

                AppendReportLine(report, "  " + Loc.GetString("health-analyzer-window-damage-type-text",
                    ("damageType", DamageTypeName(damageType)), ("amount", amount)));
            }

            if (!_reportTrauma.GetPartTraumas((organ, woundable), out var traumas))
                continue;

            foreach (var trauma in traumas)
            {
                if (TryComp<AmputationTraumaComponent>(trauma, out var amputation) &&
                    ProtoMan.TryIndex(amputation.Source, out var source))
                {
                    AppendReportLine(report, "  " + Loc.GetString("condition-body-trauma-Dismemberment", ("source", source.Name)));
                    continue;
                }

                var type = trauma.Comp.TraumaType;
                if (type == TraumaType.NerveDamage)
                {
                    AppendReportLine(report, "  " + Loc.GetString("health-analyzer-report-nerve-damage", ("part", name)));
                    continue;
                }

                var suffix = type == TraumaType.BoneDamage && TryComp<BoneComponent>(organ, out var bone)
                    ? $"-{bone.BoneSeverity}"
                    : "";
                var key = $"condition-body-trauma-{type}{suffix}";
                AppendReportLine(report, "  " + (Loc.TryGetString(key, out var localized, ("woundable", name))
                    ? localized
                    : type.ToString()));
            }
        }
    }

    private void AppendSolutionReport(StringBuilder report, string name, Solution solution)
    {
        AppendReportLine(report, name + ":");
        var hasReagents = false;
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Quantity <= 0)
                continue;

            hasReagents = true;
            var reagentName = ProtoMan.Resolve<ReagentPrototype>(reagent.Reagent.Prototype, out var prototype)
                ? prototype.LocalizedName
                : Loc.GetString("chem-master-window-unknown-reagent-text");
            AppendReportLine(report, "  " + Loc.GetString("health-analyzer-report-reagent",
                ("name", reagentName), ("quantity", reagent.Quantity)));
        }

        if (!hasReagents)
            AppendReportLine(report, "  " + Loc.GetString("health-analyzer-report-none"));
    }

    private string DamageTypeName(ProtoId<DamageTypePrototype> id)
        => ProtoMan.TryIndex(id, out var prototype) ? prototype.LocalizedName : id.ToString();

    private string FormatReportSeverity(string severity)
        => Loc.GetString("health-analyzer-report-severity", ("severity", severity.ToLowerInvariant()));

    private void AppendReportHeading(StringBuilder report, string key)
        => report.Append("[bold]").Append(FormattedMessage.EscapeText(Loc.GetString(key))).AppendLine("[/bold]");

    private void AppendReportVital(StringBuilder report, string key, string value)
        => AppendReportLine(report, $"{Loc.GetString(key)} {value}");

    private static void AppendReportCondition(StringBuilder report, string markup)
        => AppendReportLine(report, FormattedMessage.RemoveMarkupPermissive(markup));

    private static void AppendReportLine(StringBuilder report, string text)
        => report.AppendLine(FormattedMessage.EscapeText(text.ReplaceLineEndings(" ")));
}

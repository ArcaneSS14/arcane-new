using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.DocumentPrinter;
using Content.Shared.GameTicking;
using Content.Shared.Access.Components;
using Content.Shared.Inventory;
using Content.Shared.Lathe;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.DocumentPrinter;

public sealed partial class DocumentPrinterSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PaperSystem _paper = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DocumentPrinterComponent, LatheItemProducedEvent>(OnPrinted);
    }

    private void OnPrinted(Entity<DocumentPrinterComponent> ent, ref LatheItemProducedEvent args)
    {
        if (!TryComp<PaperComponent>(args.Result, out var paper))
            return;

        IdCardComponent? idCard = null;
        PdaComponent? pda = null;
        var timeText = string.Empty;
        if (ent.Comp.IsOnAutocomplete)
        {
            if (args.Actor is { } actor && !TerminatingOrDeleted(actor) &&
                _inventory.TryGetSlotEntity(actor, "id", out var slot))
            {
                TryComp(slot, out pda);
                TryComp(pda?.ContainedId ?? slot, out idCard);
            }
            var elapsed = _timing.CurTime - _ticker.RoundStartTimeSpan;
            timeText = $@"{elapsed:hh\:mm\:ss} / {GetStationDate():dd.MM.yyyy}";
        }

        var text = paper.Content.Replace("$time$", timeText);
        if (pda?.StationName is { } stationName)
            text = text.Replace("Station XX-000", stationName);
        _paper.SetContent((args.Result, paper), text
            .Replace("$name$", idCard?.FullName ?? string.Empty)
            .Replace("$job$", idCard?.LocalizedJobTitle ?? string.Empty));
    }

    private DateTime GetStationDate()
    {
        var today = DateTime.UtcNow.Date;
        var year = _cfg.GetCVar(ArcaneCVars.StationTimeUseStaticYear)
            ? _cfg.GetCVar(ArcaneCVars.StationTimeStaticYear)
            : today.Year + (long) _cfg.GetCVar(ArcaneCVars.StationTimeOffsetYears);
        var stationYear = (int) Math.Clamp(year, 1, 9999);
        return new DateTime(stationYear, today.Month,
            Math.Min(today.Day, DateTime.DaysInMonth(stationYear, today.Month)));
    }
}

using Microsoft.AspNetCore.Mvc;
using Seqodometer.Sample.Mvc.Models;

namespace Seqodometer.Sample.Mvc.Controllers;

public sealed class DispensersController(
    ISerialDispenserManager manager,
    ISerialClock clock) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? keyword, string? origin, CancellationToken ct)
    {
        var items = await BuildSummaryListAsync(keyword, origin, ct);
        return View(new DispenserIndexViewModel(keyword, origin, items, items.Count));
    }

    [HttpGet("Dispensers/Details/{name}")]
    public async Task<IActionResult> Details(string name, CancellationToken ct)
    {
        var info = await manager.GetAsync(name, ct);
        if (info is null)
        {
            return NotFound();
        }

        var sourceLabels = await BuildSourceLabelMapAsync(ct);
        var effectivePeriod = DispenserFormattingHelpers.ResolveEffectivePeriod(info.Definition);
        var splitKeys = info.Definition.Segments
            .OfType<FieldSegment>()
            .Where(static f => f.InKey)
            .Select(f => sourceLabels.TryGetValue(f.Source, out var lbl) ? lbl : f.Source)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var validation = await manager.ValidateAsync(info.Definition, ct);
        var capacityDisplay = validation.Capacity is { } cap
            ? $"{cap:N0} 組"
            : "—";

        var vm = new DispenserDetailsViewModel(
            info,
            DispenserFormattingHelpers.OriginToLabel(info.Origin),
            DispenserFormattingHelpers.SummarizeSegments(info.Definition.Segments, sourceLabels),
            DispenserFormattingHelpers.PeriodToLabel(effectivePeriod, info.Definition.Period.HasValue),
            splitKeys.Length == 0 ? "無（全合併計算）" : string.Join("、", splitKeys),
            capacityDisplay);

        return View(vm);
    }

    [HttpGet]
    public IActionResult Create()
    {
        var emptyDef = new SerialDefinition
        {
            Name = string.Empty,
            Segments = [],
        };

        return View("Wizard", new DispenserWizardViewModel(
            Mode: "create",
            InitialDefinition: emptyDef,
            PageTitle: "新增發號機",
            OriginalStructureHash: null,
            OriginalDiskSummary: null,
            OriginalStart: null,
            OriginalPeriodLabel: null,
            OriginLabel: DispenserFormattingHelpers.OriginToLabel(SerialDispenserOrigin.Own)));
    }

    [HttpGet("Dispensers/Edit/{name}")]
    public async Task<IActionResult> Edit(string name, CancellationToken ct)
    {
        var info = await manager.GetAsync(name, ct);
        if (info is null)
        {
            return NotFound();
        }

        // System default definitions must go through the Override workflow
        if (info.Origin == SerialDispenserOrigin.Inherited)
        {
            return RedirectToAction(nameof(Override), new { name });
        }

        var tpl = SerialTemplate.Compile(info.Definition);
        var effectivePeriod = DispenserFormattingHelpers.ResolveEffectivePeriod(info.Definition);
        return View("Wizard", new DispenserWizardViewModel(
            Mode: "edit",
            InitialDefinition: info.Definition,
            PageTitle: $"編輯 {info.Definition.DisplayName ?? info.Definition.Name}",
            OriginalStructureHash: tpl.StructureHash,
            OriginalDiskSummary: DispenserFormattingHelpers.SummarizeDisksOnly(info.Definition.Segments),
            OriginalStart: info.Definition.Start ?? "起始第 1 號",
            OriginalPeriodLabel: DispenserFormattingHelpers.PeriodToLabel(effectivePeriod, info.Definition.Period.HasValue),
            OriginLabel: DispenserFormattingHelpers.OriginToLabel(info.Origin)));
    }

    [HttpGet("Dispensers/Override/{name}")]
    public async Task<IActionResult> Override(string name, CancellationToken ct)
    {
        var info = await manager.GetAsync(name, ct);
        if (info is null)
        {
            return NotFound();
        }

        var tpl = SerialTemplate.Compile(info.Definition);
        var effectivePeriod = DispenserFormattingHelpers.ResolveEffectivePeriod(info.Definition);
        return View("Wizard", new DispenserWizardViewModel(
            Mode: "override",
            InitialDefinition: info.Definition,
            PageTitle: $"建立覆寫：{info.Definition.DisplayName ?? info.Definition.Name}",
            OriginalStructureHash: tpl.StructureHash,
            OriginalDiskSummary: DispenserFormattingHelpers.SummarizeDisksOnly(info.Definition.Segments),
            OriginalStart: info.Definition.Start ?? "起始第 1 號",
            OriginalPeriodLabel: DispenserFormattingHelpers.PeriodToLabel(effectivePeriod, info.Definition.Period.HasValue),
            OriginLabel: "系統預設 → 建立覆寫"));
    }

    [HttpGet("api/dispensers")]
    public async Task<IActionResult> ApiList(string? keyword, string? origin, CancellationToken ct)
    {
        var items = await BuildSummaryListAsync(keyword, origin, ct);
        return Ok(items);
    }

    [HttpGet("api/dispensers/catalog")]
    public async Task<IActionResult> ApiCatalog(CancellationToken ct)
    {
        var catalog = await manager.GetCatalogAsync(ct);
        var now = await clock.GetNowAsync(ct);
        return Ok(new
        {
            catalog.Disks,
            catalog.ValueSources,
            catalog.Periods,
            PreviewDate = now.ToString("yyyyMMdd"),
        });
    }

    [HttpGet("api/dispensers/values/{source}")]
    public async Task<IActionResult> ApiListValues(
        string source,
        string? keyword,
        int skip = 0,
        int take = 5,
        CancellationToken ct = default)
    {
        try
        {
            var result = await manager.ListValuesAsync(source, new SerialValueQuery(keyword, skip, take), ct);
            return Ok(result);
        }
        catch (SerialValueSourceNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (SeqodometerException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("api/dispensers/check-name/{name}")]
    public async Task<IActionResult> ApiCheckName(string name, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Ok(new { exists = false });
        }

        var existing = await manager.GetAsync(name.Trim(), ct);
        if (existing is null)
        {
            return Ok(new { exists = false });
        }

        return Ok(new
        {
            exists = true,
            origin = existing.Origin.ToString().ToLowerInvariant(),
            originLabel = DispenserFormattingHelpers.OriginToLabel(existing.Origin),
            displayName = existing.Definition.DisplayName ?? existing.Definition.Name,
        });
    }

    [HttpPost("api/dispensers/validate")]
    public async Task<IActionResult> ApiValidate([FromBody] ValidateDispenserRequest request, CancellationToken ct)
    {
        if (request?.Definition is null)
        {
            return BadRequest(new { message = "缺少發號機定義內容。" });
        }

        var result = await manager.ValidateAsync(request.Definition, ct);
        var effectivePeriod = DispenserFormattingHelpers.ResolveEffectivePeriod(request.Definition);
        var periodLabel = DispenserFormattingHelpers.PeriodToLabel(effectivePeriod, request.Definition.Period.HasValue);

        long? remaining = null;
        ImpactComparisonViewModel? impact = null;

        if (result.IsValid)
        {
            var compiledNew = SerialTemplate.Compile(request.Definition);
            remaining = compiledNew.RemainingCapacity;

            if (!string.IsNullOrWhiteSpace(request.OriginalName))
            {
                var origInfo = await manager.GetAsync(request.OriginalName, ct);
                if (origInfo is not null)
                {
                    var compiledOrig = SerialTemplate.Compile(origInfo.Definition);
                    var sourceLabels = await BuildSourceLabelMapAsync(ct);

                    var prevSplits = origInfo.Definition.Segments
                        .OfType<FieldSegment>()
                        .Where(static f => f.InKey)
                        .Select(f => sourceLabels.TryGetValue(f.Source, out var lbl) ? lbl : f.Source)
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();
                    var newSplits = request.Definition.Segments
                        .OfType<FieldSegment>()
                        .Where(static f => f.InKey)
                        .Select(f => sourceLabels.TryGetValue(f.Source, out var lbl) ? lbl : f.Source)
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();

                    var origPeriod = DispenserFormattingHelpers.ResolveEffectivePeriod(origInfo.Definition);
                    impact = new ImpactComparisonViewModel(
                        HasPrevious: true,
                        WillSwitchCounterSequence: !string.Equals(compiledOrig.StructureHash, compiledNew.StructureHash, StringComparison.Ordinal),
                        PreviousDiskSummary: DispenserFormattingHelpers.SummarizeDisksOnly(origInfo.Definition.Segments),
                        NewDiskSummary: DispenserFormattingHelpers.SummarizeDisksOnly(request.Definition.Segments),
                        PreviousPeriodLabel: DispenserFormattingHelpers.PeriodToLabel(origPeriod, origInfo.Definition.Period.HasValue),
                        NewPeriodLabel: periodLabel,
                        PreviousSplitFieldsLabel: prevSplits.Length == 0 ? "無" : string.Join("、", prevSplits),
                        NewSplitFieldsLabel: newSplits.Length == 0 ? "無" : string.Join("、", newSplits),
                        PreviousStart: string.IsNullOrWhiteSpace(origInfo.Definition.Start) ? "起始第 1 號" : origInfo.Definition.Start,
                        NewStart: string.IsNullOrWhiteSpace(request.Definition.Start) ? "起始第 1 號" : request.Definition.Start);
                }
            }
        }

        return Ok(new ValidateDispenserResponse(
            result.IsValid,
            result.Errors,
            result.Messages,
            result.Capacity,
            remaining,
            result.Samples,
            periodLabel,
            impact));
    }

    [HttpPost("api/dispensers/save")]
    public async Task<IActionResult> ApiSave([FromBody] SerialDefinition definition, CancellationToken ct)
    {
        if (definition is null)
        {
            return BadRequest(new { message = "缺少發號機定義內容。" });
        }

        try
        {
            await manager.SaveAsync(definition, ct);
            var savedName = Uri.EscapeDataString(definition.Name);
            return Ok(new
            {
                saved = true,
                redirectUrl = $"/Dispensers/Details/{savedName}?saved=1",
                message = $"已儲存「{definition.DisplayName ?? definition.Name}」發號機。正式編號會在儲存業務單據時產生。",
            });
        }
        catch (SerialValidationException ex)
        {
            return BadRequest(new { errors = ex.Errors, messages = ex.Messages });
        }
    }

    [HttpDelete("api/dispensers/{name}")]
    public async Task<IActionResult> ApiDelete(string name, CancellationToken ct)
    {
        var outcome = await manager.DeleteAsync(name, ct);
        if (outcome == SerialDeleteOutcome.NotFound)
        {
            return NotFound(new { outcome = outcome.ToString(), message = $"找不到發號機「{name}」。" });
        }

        var message = outcome switch
        {
            SerialDeleteOutcome.Deleted => $"已刪除「{name}」設定（既有單據與歷史計數保留）。",
            SerialDeleteOutcome.RevertedToInherited => $"已移除覆寫，「{name}」已還原為系統預設設定。",
            SerialDeleteOutcome.Inherited => $"「{name}」目前為系統預設，未變更底層設定。",
            _ => "作業完成。",
        };

        return Ok(new
        {
            outcome = outcome.ToString(),
            message,
        });
    }

    private async Task<IReadOnlyList<DispenserSummaryItem>> BuildSummaryListAsync(
        string? keyword,
        string? originFilter,
        CancellationToken ct)
    {
        var list = await manager.ListAsync(ct);
        var sourceLabels = await BuildSourceLabelMapAsync(ct);

        IEnumerable<SerialDispenserInfo> query = list;
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            query = query.Where(x =>
                x.Definition.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (x.Definition.DisplayName?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (!string.IsNullOrWhiteSpace(originFilter)
            && Enum.TryParse<SerialDispenserOrigin>(originFilter, ignoreCase: true, out var targetOrigin))
        {
            query = query.Where(x => x.Origin == targetOrigin);
        }

        return query.Select(info =>
        {
            var effectivePeriod = DispenserFormattingHelpers.ResolveEffectivePeriod(info.Definition);
            return new DispenserSummaryItem(
                info.Definition.Name,
                info.Definition.DisplayName ?? info.Definition.Name,
                info.Origin,
                DispenserFormattingHelpers.OriginToLabel(info.Origin),
                DispenserFormattingHelpers.PeriodToLabel(effectivePeriod, info.Definition.Period.HasValue),
                DispenserFormattingHelpers.SummarizeSegments(info.Definition.Segments, sourceLabels));
        }).ToArray();
    }

    private async Task<IReadOnlyDictionary<string, string>> BuildSourceLabelMapAsync(CancellationToken ct)
    {
        var catalog = await manager.GetCatalogAsync(ct);
        return catalog.ValueSources.ToDictionary(
            static v => v.Name,
            static v => string.IsNullOrWhiteSpace(v.DisplayName) ? v.Name : v.DisplayName,
            StringComparer.Ordinal);
    }
}

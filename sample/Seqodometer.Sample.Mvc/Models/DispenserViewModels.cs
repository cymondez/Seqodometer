using System.Text;

namespace Seqodometer.Sample.Mvc.Models;

public sealed record DispenserSummaryItem(
    string Name,
    string DisplayName,
    SerialDispenserOrigin Origin,
    string OriginLabel,
    string PeriodLabel,
    string FormatSummary);

public sealed record DispenserIndexViewModel(
    string? Keyword,
    string? OriginFilter,
    IReadOnlyList<DispenserSummaryItem> Items,
    int TotalCount);

public sealed record DispenserDetailsViewModel(
    SerialDispenserInfo Info,
    string OriginLabel,
    string FormatSummary,
    string PeriodLabel,
    string SplitKeyLabel,
    string CapacityDisplay);

public sealed record DispenserWizardViewModel(
    string Mode, // "create" | "edit" | "override"
    SerialDefinition InitialDefinition,
    string PageTitle,
    string? OriginalStructureHash,
    string? OriginalDiskSummary,
    string? OriginalStart,
    string? OriginalPeriodLabel,
    string? OriginLabel);

public sealed record ValidateDispenserRequest(
    SerialDefinition Definition,
    string? OriginalName = null);

public sealed record ImpactComparisonViewModel(
    bool HasPrevious,
    bool WillSwitchCounterSequence,
    string PreviousDiskSummary,
    string NewDiskSummary,
    string PreviousPeriodLabel,
    string NewPeriodLabel,
    string PreviousSplitFieldsLabel,
    string NewSplitFieldsLabel,
    string PreviousStart,
    string NewStart);

public sealed record ValidateDispenserResponse(
    bool IsValid,
    IReadOnlyList<SerialValidationError> Errors,
    IReadOnlyList<string> Messages,
    long? Capacity,
    long? RemainingCapacity,
    IReadOnlyList<string> Samples,
    string PeriodLabel,
    ImpactComparisonViewModel? Impact);

public sealed record CreateWorkOrderInputModel
{
    public string DispenserName { get; set; } = "work-order";
    public string PlantKey { get; set; } = "tpe";
    public string MachineKey { get; set; } = "m-07";
    public string Description { get; set; } = "裁切作業（示例）";
    public bool SimulateFailure { get; set; }
}

public sealed class WorkOrderPageViewModel
{
    public CreateWorkOrderInputModel Form { get; init; } = new();
    public IReadOnlyList<SerialDispenserInfo> AvailableDispensers { get; init; } = [];
    public IReadOnlyList<SerialValueOption> Plants { get; init; } = [];
    public IReadOnlyList<SerialValueOption> Machines { get; init; } = [];
    public IReadOnlyList<Data.WorkOrder> Orders { get; init; } = [];
    public string? ActiveDemoDate { get; init; }
    public string EffectiveClockDisplay { get; init; } = string.Empty;
    public string? SuccessMessage { get; init; }
    public string? CreatedOrderNo { get; init; }
    public string? StaticMemberCode { get; init; }
    public string? ErrorTitle { get; init; }
    public string? ErrorDetail { get; init; }
    public IReadOnlyList<string> ErrorSuggestions { get; init; } = [];
}

public static class DispenserFormattingHelpers
{
    public static string OriginToLabel(SerialDispenserOrigin origin) => origin switch
    {
        SerialDispenserOrigin.Own => "自訂建立",
        SerialDispenserOrigin.Inherited => "系統預設",
        SerialDispenserOrigin.Overridden => "已覆寫預設",
        _ => origin.ToString(),
    };

    public static string PeriodToLabel(SequencePeriod period, bool isExplicit)
    {
        var unit = period switch
        {
            SequencePeriod.None => "不重編（累計）",
            SequencePeriod.Year => "每年",
            SequencePeriod.Month => "每月",
            SequencePeriod.Day => "每日",
            _ => period.ToString(),
        };
        return isExplicit ? unit : $"自動判定：{unit}";
    }

    public static string SummarizeSegments(IReadOnlyList<SerialSegment> segments, IReadOnlyDictionary<string, string>? sourceLabels = null)
    {
        if (segments.Count == 0)
        {
            return "尚未設定片段";
        }

        var parts = new List<string>();
        for (var i = 0; i < segments.Count; i++)
        {
            switch (segments[i])
            {
                case DateSegment:
                    parts.Add("日期");
                    break;
                case LiteralSegment lit:
                    parts.Add(lit.Text == "-" ? "－" : $"「{lit.Text}」");
                    break;
                case FieldSegment field:
                    parts.Add(sourceLabels is not null && sourceLabels.TryGetValue(field.Source, out var label)
                        ? label
                        : field.Source);
                    break;
                case DiskSegment { Kind: DiskKind.Digit }:
                    var digitCount = 1;
                    while (i + 1 < segments.Count && segments[i + 1] is DiskSegment { Kind: DiskKind.Digit })
                    {
                        digitCount++;
                        i++;
                    }
                    parts.Add(digitCount == 1 ? "1 位數字盤" : $"{digitCount} 位數字盤");
                    break;
                case DiskSegment { Kind: DiskKind.Alpha }:
                    parts.Add("英文盤");
                    break;
                case DiskSegment { Kind: DiskKind.Custom, Symbols: { } syms }:
                    parts.Add($"自訂盤({syms.Count}符號)");
                    break;
            }
        }

        return string.Join(" ", parts);
    }

    public static string SummarizeDisksOnly(IReadOnlyList<SerialSegment> segments)
    {
        var disks = segments.OfType<DiskSegment>().ToArray();
        if (disks.Length == 0) return "無計數盤";

        var sb = new StringBuilder();
        var parts = new List<string>();
        for (var i = 0; i < disks.Length; i++)
        {
            var d = disks[i];
            if (d.Kind == DiskKind.Digit)
            {
                var count = 1;
                while (i + 1 < disks.Length && disks[i + 1].Kind == DiskKind.Digit)
                {
                    count++;
                    i++;
                }
                parts.Add($"{count} 位數字");
            }
            else if (d.Kind == DiskKind.Alpha)
            {
                parts.Add("英文");
            }
            else
            {
                parts.Add($"自訂({d.Symbols?.Count ?? 0})");
            }
        }
        sb.Append(string.Join(" ＋ ", parts));
        return sb.ToString();
    }

    public static SequencePeriod ResolveEffectivePeriod(SerialDefinition def)
    {
        if (def.Period.HasValue)
        {
            return def.Period.Value;
        }

        try
        {
            return SerialTemplate.Compile(def).Period;
        }
        catch (SerialValidationException)
        {
            return SequencePeriod.None;
        }
    }
}

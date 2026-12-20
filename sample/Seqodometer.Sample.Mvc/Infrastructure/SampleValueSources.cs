namespace Seqodometer.Sample.Mvc.Infrastructure;

public sealed class PlantValueSource : IListableContextValueSource
{
    private static readonly SerialValueOption[] Plants =
    [
        new("tpe", "TPE", "台北廠"),
        new("txg", "TXG", "台中廠"),
        new("khh", "KHH", "高雄廠"),
    ];

    public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = context.GetRequiredInput<string>();
        var match = Plants.FirstOrDefault(p =>
            p.Key.Equals(raw, StringComparison.OrdinalIgnoreCase)
            || p.Text.Equals(raw, StringComparison.OrdinalIgnoreCase));

        return match is not null
            ? Task.FromResult(new SerialValue(match.Key, match.Text))
            : throw new SeqodometerException($"無效的廠別代碼「{raw}」，請從合法廠別清單選擇。");
    }

    public Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(FilterAndPage(Plants, query));
    }

    internal static IReadOnlyList<SerialValueOption> All => Plants;

    internal static SerialValueListResult FilterAndPage(IReadOnlyList<SerialValueOption> source, SerialValueQuery query)
    {
        IEnumerable<SerialValueOption> filtered = source;
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = query.Keyword.Trim();
            filtered = source.Where(x =>
                x.Key.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || x.Text.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (x.DisplayName?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var list = filtered as IReadOnlyList<SerialValueOption> ?? [.. filtered];
        var skip = Math.Max(0, query.Skip);
        var take = Math.Clamp(query.Take, 1, SerialValueQuery.MaxTake);
        return new SerialValueListResult(list.Skip(skip).Take(take).ToArray(), list.Count);
    }
}

public sealed class MachineValueSource : IListableContextValueSource
{
    private static readonly SerialValueOption[] Machines =
    [
        new("m-07", "M07", "裁切機 07"),
        new("m-08", "M08", "裁切機 08"),
        new("m-09", "M09", "成型機 09"),
        new("m-10", "M10", "包裝機 10"),
        new("m-11", "M11", "沖壓機 11"),
        new("m-12", "M12", "檢測站 12"),
    ];

    public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = context.GetRequiredInput<string>();
        var match = Machines.FirstOrDefault(m =>
            m.Key.Equals(raw, StringComparison.OrdinalIgnoreCase)
            || m.Text.Equals(raw, StringComparison.OrdinalIgnoreCase));

        return match is not null
            ? Task.FromResult(new SerialValue(match.Key, match.Text))
            : throw new SeqodometerException($"無效的機器代號「{raw}」，設備可能已停用或不存在。");
    }

    public Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(PlantValueSource.FilterAndPage(Machines, query));
    }

    internal static IReadOnlyList<SerialValueOption> All => Machines;
}

public sealed class EnvironmentValueSource(IHostEnvironment environment) : IContextValueSource
{
    public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var code = environment.EnvironmentName switch
        {
            "Production" => "PROD",
            "Staging" => "STG",
            _ => "DEV",
        };
        return Task.FromResult(new SerialValue(code, code));
    }
}

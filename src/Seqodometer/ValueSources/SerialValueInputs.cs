namespace Seqodometer;

internal static class SerialValueInputs
{
    public static IReadOnlyDictionary<string, object?> Normalize(IReadOnlyDictionary<string, object?>? inputs)
    {
        if (inputs is null || inputs.Count == 0)
        {
            return EmptyDictionary.Instance;
        }

        var normalized = new Dictionary<string, object?>(inputs.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in inputs)
        {
            normalized[pair.Key] = pair.Value;
        }

        return normalized;
    }

    public static SerialValueListResult FilterAndPage(IEnumerable<SerialValueOption> options, SerialValueQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var filtered = options;
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = query.Keyword.Trim();
            filtered = options.Where(o =>
                o.Key.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || o.Text.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (o.DisplayName?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var all = filtered as IReadOnlyList<SerialValueOption> ?? [.. filtered];
        var skip = Math.Max(0, query.Skip);
        var take = Math.Clamp(query.Take, 1, SerialValueQuery.MaxTake);
        var page = all.Skip(skip).Take(take).ToArray();
        return new SerialValueListResult(page, all.Count);
    }

    private sealed class EmptyDictionary
    {
        public static IReadOnlyDictionary<string, object?> Instance { get; } =
            new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    }
}

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Seqodometer;

/// <summary>
/// 編譯完成的不可變混合基數里程表樣板（無狀態、執行緒安全，可於工廠快取中長駐共用）。
/// </summary>
public sealed class SerialTemplate
{
    private static readonly string[] DigitSymbols =
        ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

    private static readonly string[] AlphaSymbols =
        ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
         "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z"];

    private readonly IReadOnlyList<IReadOnlyList<string>> _diskSymbols;
    private readonly IReadOnlyList<string> _inKeyFields;

    private SerialTemplate(
        SerialDefinition definition,
        SequencePeriod period,
        long startOffset,
        long capacity,
        string structureHash,
        IReadOnlyList<IReadOnlyList<string>> diskSymbols,
        IReadOnlyList<string> inKeyFields)
    {
        Definition = definition;
        Period = period;
        StartOffset = startOffset;
        Capacity = capacity;
        StructureHash = structureHash;
        _diskSymbols = diskSymbols;
        _inKeyFields = inKeyFields;
    }

    /// <summary>來源發號機定義。</summary>
    public SerialDefinition Definition { get; }

    /// <summary>發號機名稱。</summary>
    public string Name => Definition.Name;

    /// <summary>單期單鍵空間下的總容量（各計數盤基數之乘積）。</summary>
    public long Capacity { get; }

    /// <summary>起始整數偏移量（0-based）。</summary>
    public long StartOffset { get; }

    /// <summary>生效的計數重設期間。</summary>
    public SequencePeriod Period { get; }

    /// <summary>涵蓋計數盤結構、入鍵欄位名、期間與起始偏移量之 8 碼十六進位結構雜湊。</summary>
    public string StructureHash { get; }

    /// <summary>自 <see cref="StartOffset"/> 起剩餘可發出的最大次數（傳給計數倉儲的 <c>maxValue</c>）。</summary>
    public long RemainingCapacity => Capacity - StartOffset;

    /// <summary>驗證並編譯發號機定義；若定義無效則拋出 <see cref="SerialValidationException"/>。</summary>
    /// <param name="definition">發號機定義。</param>
    /// <param name="formatter">選填的訊息格式化器，用於格式化例外訊息。</param>
    /// <returns>編譯完成的不可變樣板。</returns>
    public static SerialTemplate Compile(SerialDefinition definition, ISerialMessageFormatter? formatter = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var (template, errors) = TryCompileInternal(definition);
        if (template is not null)
        {
            return template;
        }

        var fmt = formatter ?? new EmbeddedSerialMessageFormatter();
        var messages = errors.Select(fmt.Format).ToArray();
        throw new SerialValidationException(errors, messages);
    }

    internal static (SerialTemplate? Template, IReadOnlyList<SerialValidationError> Errors) TryCompileInternal(
        SerialDefinition definition)
    {
        var errors = new List<SerialValidationError>();

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            errors.Add(new SerialValidationError("dispenser.name.required", []));
        }
        else
        {
            if (definition.Name.Length > SerialDefinition.MaxNameLength)
            {
                errors.Add(new SerialValidationError(
                    "dispenser.name.too_long",
                    [definition.Name.Length, SerialDefinition.MaxNameLength]));
            }

            if (!definition.Name.All(IsValidNameChar))
            {
                errors.Add(new SerialValidationError("dispenser.name.invalid_chars", [definition.Name]));
            }
        }

        if (definition.DisplayName is not null && definition.DisplayName.Length > SerialDefinition.MaxDisplayNameLength)
        {
            errors.Add(new SerialValidationError(
                "dispenser.display_name.too_long",
                [definition.DisplayName.Length, SerialDefinition.MaxDisplayNameLength]));
        }

        var segments = definition.Segments ?? [];
        if (segments.Count == 0)
        {
            errors.Add(new SerialValidationError("dispenser.segments.empty", []));
        }

        var hasYear = false;
        var hasMonth = false;
        var hasDay = false;
        var diskSymbols = new List<IReadOnlyList<string>>();
        var inKeyFieldSet = new HashSet<string>(StringComparer.Ordinal);
        long capacity = 1;
        var capacityOverflow = false;
        var diskRulesValid = true;

        foreach (var segment in segments)
        {
            switch (segment)
            {
                case LiteralSegment literal:
                    if (string.IsNullOrEmpty(literal.Text))
                    {
                        errors.Add(new SerialValidationError("segment.literal.empty", []));
                    }
                    break;

                case DateSegment date:
                    if (!DateFormatAnalyzer.TryAnalyze(date.Format, out var cov))
                    {
                        errors.Add(new SerialValidationError("segment.date.format_invalid", [date.Format]));
                    }
                    else
                    {
                        hasYear |= cov.HasYear;
                        hasMonth |= cov.HasMonth;
                        hasDay |= cov.HasDay;
                    }
                    break;

                case FieldSegment field:
                    if (string.IsNullOrWhiteSpace(field.Source))
                    {
                        errors.Add(new SerialValidationError("segment.field.source_required", []));
                    }
                    else if (field.InKey)
                    {
                        inKeyFieldSet.Add(field.Source);
                    }
                    break;

                case DiskSegment disk:
                    var symbols = ResolveDiskSymbols(disk, errors, ref diskRulesValid);
                    if (symbols is not null)
                    {
                        diskSymbols.Add(symbols);
                        try
                        {
                            checked
                            {
                                capacity *= symbols.Count;
                            }
                        }
                        catch (OverflowException)
                        {
                            capacityOverflow = true;
                        }
                    }
                    break;

                default:
                    errors.Add(new SerialValidationError("segment.unknown", [segment?.GetType().Name]));
                    break;
            }
        }

        if (diskSymbols.Count == 0 && diskRulesValid)
        {
            errors.Add(new SerialValidationError("dispenser.disks.missing", []));
        }

        if (diskRulesValid && diskSymbols.Count >= 2 && HasAmbiguousDiskEncoding(diskSymbols))
        {
            errors.Add(new SerialValidationError("dispenser.disks.ambiguous", []));
            diskRulesValid = false;
        }

        if (capacityOverflow)
        {
            errors.Add(new SerialValidationError("dispenser.capacity.overflow", []));
        }

        var coverage = new DateTokenCoverage(hasYear, hasMonth, hasDay);
        var effectivePeriod = definition.Period ?? DateFormatAnalyzer.InferPeriod(coverage);

        ValidatePeriodHierarchy(coverage, definition.Period, effectivePeriod, errors);

        long startOffset = 0;
        if (!string.IsNullOrEmpty(definition.Start))
        {
            if (diskSymbols.Count == 0 || !diskRulesValid || capacityOverflow)
            {
                errors.Add(new SerialValidationError("dispenser.start.invalid", [definition.Start]));
            }
            else if (!TryParseOffset(diskSymbols, definition.Start, out startOffset) || startOffset >= capacity)
            {
                errors.Add(new SerialValidationError("dispenser.start.invalid", [definition.Start]));
            }
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        var inKeyFields = inKeyFieldSet.OrderBy(static f => f, StringComparer.Ordinal).ToArray();
        var structureHash = ComputeStructureHash(definition.Segments!, diskSymbols, inKeyFields, effectivePeriod, startOffset);

        return (
            new SerialTemplate(
                definition,
                effectivePeriod,
                startOffset,
                capacity,
                structureHash,
                diskSymbols,
                inKeyFields),
            errors);
    }

    /// <summary>推導指定時間點對應的期間鍵。</summary>
    /// <param name="date">單次時鐘快照時間。</param>
    /// <returns>格式固定四位年份之期間鍵（不重設則為 <c>null</c>）。</returns>
    public string? PeriodOf(DateTimeOffset date) => DateFormatAnalyzer.FormatPeriodKey(Period, date);

    /// <summary>依據結構雜湊與入鍵欄位值合成長度永遠不超過 128 的序列名稱。</summary>
    /// <param name="fields">當次取號解析完成的欄位值字典。</param>
    /// <returns>計數序列鍵名（格式 <c>sn:{Name}:{h8}[:{k32}]</c>）。</returns>
    public string CounterName(IReadOnlyDictionary<string, SerialValue> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        if (_inKeyFields.Count == 0)
        {
            return $"sn:{Definition.Name}:{StructureHash}";
        }

        var hash32 = ComputeInKeyValuesHash(fields);
        return $"sn:{Definition.Name}:{StructureHash}:{hash32}";
    }

    /// <summary>將整數偏移量執行由右至左混合基數分解並渲染最終單號。</summary>
    /// <param name="date">單次時鐘快照時間。</param>
    /// <param name="fields">當次取號解析完成的欄位值字典。</param>
    /// <param name="offset">要渲染的 0-based 計數器總偏移量（<c>StartOffset + ordinal - 1</c>）。</param>
    /// <returns>完整格式化的編號字串。</returns>
    public string Render(
        DateTimeOffset date,
        IReadOnlyDictionary<string, SerialValue> fields,
        long offset)
    {
        ArgumentNullException.ThrowIfNull(fields);

        if (offset < 0 || offset >= Capacity)
        {
            throw new SerialExhaustedException(Definition.Name, PeriodOf(date));
        }

        var diskCount = _diskSymbols.Count;
        var indices = new int[diskCount];
        var remaining = offset;
        for (var i = diskCount - 1; i >= 0; i--)
        {
            var radix = _diskSymbols[i].Count;
            indices[i] = (int)(remaining % radix);
            remaining /= radix;
        }

        var sb = new StringBuilder();
        var diskCursor = 0;
        foreach (var segment in Definition.Segments)
        {
            switch (segment)
            {
                case LiteralSegment literal:
                    sb.Append(literal.Text);
                    break;
                case DateSegment dateSeg:
                    sb.Append(date.ToString(dateSeg.Format, CultureInfo.InvariantCulture));
                    break;
                case FieldSegment field:
                    if (!fields.TryGetValue(field.Source, out var val))
                    {
                        throw new SeqodometerException($"Resolved value for field '{field.Source}' is missing during render.");
                    }
                    sb.Append(val.Text);
                    break;
                case DiskSegment:
                    sb.Append(_diskSymbols[diskCursor][indices[diskCursor]]);
                    diskCursor++;
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>以深度優先回溯（DFS）將起號字串解析為唯一混合基數整數偏移量。</summary>
    internal static bool TryParseOffset(
        IReadOnlyList<IReadOnlyList<string>> diskSymbols,
        string start,
        out long offset)
    {
        offset = 0;
        return diskSymbols.Count > 0 ? TryParseRecursive(diskSymbols, start, diskIndex: 0, charIndex: 0, acc: 0, out offset) : false;
    }

    private static bool TryParseRecursive(
        IReadOnlyList<IReadOnlyList<string>> diskSymbols,
        string start,
        int diskIndex,
        int charIndex,
        long acc,
        out long offset)
    {
        if (diskIndex == diskSymbols.Count)
        {
            if (charIndex == start.Length)
            {
                offset = acc;
                return true;
            }

            offset = 0;
            return false;
        }

        var symbols = diskSymbols[diskIndex];
        var radix = symbols.Count;
        var span = start.AsSpan(charIndex);

        for (var symbolIndex = 0; symbolIndex < radix; symbolIndex++)
        {
            var sym = symbols[symbolIndex];
            if (!span.StartsWith(sym, StringComparison.Ordinal))
            {
                continue;
            }

            long nextAcc;
            try
            {
                nextAcc = checked(acc * radix + symbolIndex);
            }
            catch (OverflowException)
            {
                continue;
            }

            if (TryParseRecursive(diskSymbols, start, diskIndex + 1, charIndex + sym.Length, nextAcc, out offset))
            {
                return true;
            }
        }

        offset = 0;
        return false;
    }

    private static IReadOnlyList<string>? ResolveDiskSymbols(
        DiskSegment disk,
        List<SerialValidationError> errors,
        ref bool diskRulesValid)
    {
        switch (disk.Kind)
        {
            case DiskKind.Digit:
                return DigitSymbols;

            case DiskKind.Alpha:
                return AlphaSymbols;

            case DiskKind.Custom:
                if (disk.Symbols is null || disk.Symbols.Count < 2)
                {
                    errors.Add(new SerialValidationError("segment.disk.symbols_required", []));
                    diskRulesValid = false;
                    return null;
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var sym in disk.Symbols)
                {
                    if (string.IsNullOrEmpty(sym))
                    {
                        errors.Add(new SerialValidationError("segment.disk.symbol_empty", []));
                        diskRulesValid = false;
                        return null;
                    }

                    if (!seen.Add(sym))
                    {
                        errors.Add(new SerialValidationError("segment.disk.symbols_duplicate", [sym]));
                        diskRulesValid = false;
                        return null;
                    }
                }

                return disk.Symbols;

            default:
                errors.Add(new SerialValidationError("segment.disk.kind_invalid", [disk.Kind]));
                diskRulesValid = false;
                return null;
        }
    }

    private static void ValidatePeriodHierarchy(
        DateTokenCoverage cov,
        SequencePeriod? explicitPeriod,
        SequencePeriod effectivePeriod,
        List<SerialValidationError> errors)
    {
        switch (effectivePeriod)
        {
            case SequencePeriod.Day:
                if (!cov.HasYear || !cov.HasMonth || !cov.HasDay)
                {
                    errors.Add(new SerialValidationError(
                        explicitPeriod.HasValue ? "segment.period.finer_than_date" : "segment.date.hierarchy_incomplete",
                        [effectivePeriod]));
                }
                break;

            case SequencePeriod.Month:
                if (!cov.HasYear || !cov.HasMonth)
                {
                    errors.Add(new SerialValidationError(
                        explicitPeriod.HasValue ? "segment.period.finer_than_date" : "segment.date.hierarchy_incomplete",
                        [effectivePeriod]));
                }
                break;

            case SequencePeriod.Year:
                if (!cov.HasYear)
                {
                    errors.Add(new SerialValidationError(
                        explicitPeriod.HasValue ? "segment.period.finer_than_date" : "segment.date.hierarchy_incomplete",
                        [effectivePeriod]));
                }
                break;

            case SequencePeriod.None:
                // Coarsest possible period; if explicit None, allowed even with dates.
                // When Period is omitted (inferred), InferPeriod returns None only when no Y/M/D exist.
                break;
        }
    }

    private static string ComputeStructureHash(
        IReadOnlyList<SerialSegment> segments,
        IReadOnlyList<IReadOnlyList<string>> diskSymbols,
        IReadOnlyList<string> inKeyFields,
        SequencePeriod period,
        long startOffset)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        // Disks (kind + ordered symbol table)
        var diskKinds = segments.OfType<DiskSegment>().Select(static d => d.Kind).ToArray();
        writer.Write(diskSymbols.Count);
        for (var i = 0; i < diskSymbols.Count; i++)
        {
            writer.Write((int)diskKinds[i]);
            writer.Write(diskSymbols[i].Count);
            foreach (var sym in diskSymbols[i])
            {
                writer.Write(sym);
            }
        }

        // Sorted InKey fields
        writer.Write(inKeyFields.Count);
        foreach (var field in inKeyFields)
        {
            writer.Write(field);
        }

        // Period and StartOffset
        writer.Write((int)period);
        writer.Write(startOffset);
        writer.Flush();

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length), hash);
        return Convert.ToHexStringLower(hash[..4]);
    }

    private string ComputeInKeyValuesHash(IReadOnlyDictionary<string, SerialValue> fields)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write(_inKeyFields.Count);
        foreach (var source in _inKeyFields)
        {
            writer.Write(source);
            if (!fields.TryGetValue(source, out var value))
            {
                throw new SeqodometerException($"InKey field '{source}' was not resolved before CounterName calculation.");
            }
            writer.Write(value.Key);
        }

        writer.Flush();
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length), hash);
        return Convert.ToHexStringLower(hash[..16]);
    }

    private static bool IsValidNameChar(char c)
        => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '.' or '_' or '-';

    internal static bool HasAmbiguousDiskEncoding(IReadOnlyList<IReadOnlyList<string>> diskSymbols)
    {
        var diskCount = diskSymbols.Count;
        if (diskCount < 2)
        {
            return false;
        }

        // Fast path: fixed-width symbols per disk are strictly uniquely decodable
        var allUniformLength = true;
        foreach (var disk in diskSymbols)
        {
            var len = disk[0].Length;
            for (var i = 1; i < disk.Count; i++)
            {
                if (disk[i].Length != len)
                {
                    allUniformLength = false;
                    break;
                }
            }

            if (!allUniformLength)
            {
                break;
            }
        }

        if (allUniformLength)
        {
            return false;
        }

        var visited = new HashSet<(int I, int J, byte Side, string Rem, bool Diverged)>();
        var queue = new Queue<(int I, int J, byte Side, string Rem, bool Diverged)>();

        void Enqueue(int i, int j, byte side, string rem, bool diverged)
        {
            var state = (i, j, side, rem, diverged);
            if (visited.Add(state))
            {
                queue.Enqueue(state);
            }
        }

        Enqueue(0, 0, 0, string.Empty, false);

        while (queue.Count > 0)
        {
            var (i, j, side, rem, diverged) = queue.Dequeue();

            if (side == 0)
            {
                if (i == diskCount && j == diskCount)
                {
                    if (diverged)
                    {
                        return true;
                    }

                    continue;
                }

                if (i == diskCount || j == diskCount)
                {
                    continue;
                }

                if (i == j && !diverged)
                {
                    // Synchronized identical choice on disk i -> look for first divergence later
                    Enqueue(i + 1, j + 1, 0, string.Empty, false);

                    var symbols = diskSymbols[i];
                    for (var a = 0; a < symbols.Count; a++)
                    {
                        var sa = symbols[a];
                        for (var b = a + 1; b < symbols.Count; b++)
                        {
                            var sb = symbols[b];
                            if (sa.StartsWith(sb, StringComparison.Ordinal))
                            {
                                Enqueue(i + 1, j + 1, 1, sa[sb.Length..], true);
                            }
                            else if (sb.StartsWith(sa, StringComparison.Ordinal))
                            {
                                Enqueue(i + 1, j + 1, 2, sb[sa.Length..], true);
                            }
                        }
                    }
                }
                else
                {
                    foreach (var su in diskSymbols[i])
                    {
                        foreach (var sv in diskSymbols[j])
                        {
                            if (string.Equals(su, sv, StringComparison.Ordinal))
                            {
                                Enqueue(i + 1, j + 1, 0, string.Empty, true);
                            }
                            else if (su.StartsWith(sv, StringComparison.Ordinal))
                            {
                                Enqueue(i + 1, j + 1, 1, su[sv.Length..], true);
                            }
                            else if (sv.StartsWith(su, StringComparison.Ordinal))
                            {
                                Enqueue(i + 1, j + 1, 2, sv[su.Length..], true);
                            }
                        }
                    }
                }
            }
            else if (side == 1)
            {
                if (j >= diskCount)
                {
                    continue;
                }

                foreach (var sv in diskSymbols[j])
                {
                    if (rem.Length == sv.Length && string.Equals(rem, sv, StringComparison.Ordinal))
                    {
                        Enqueue(i, j + 1, 0, string.Empty, true);
                    }
                    else if (rem.StartsWith(sv, StringComparison.Ordinal))
                    {
                        Enqueue(i, j + 1, 1, rem[sv.Length..], true);
                    }
                    else if (sv.StartsWith(rem, StringComparison.Ordinal))
                    {
                        Enqueue(i, j + 1, 2, sv[rem.Length..], true);
                    }
                }
            }
            else
            {
                if (i >= diskCount)
                {
                    continue;
                }

                foreach (var su in diskSymbols[i])
                {
                    if (rem.Length == su.Length && string.Equals(rem, su, StringComparison.Ordinal))
                    {
                        Enqueue(i + 1, j, 0, string.Empty, true);
                    }
                    else if (rem.StartsWith(su, StringComparison.Ordinal))
                    {
                        Enqueue(i + 1, j, 2, rem[su.Length..], true);
                    }
                    else if (su.StartsWith(rem, StringComparison.Ordinal))
                    {
                        Enqueue(i + 1, j, 1, su[rem.Length..], true);
                    }
                }
            }
        }

        return false;
    }
}

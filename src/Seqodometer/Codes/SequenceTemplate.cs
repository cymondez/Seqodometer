using System.Globalization;
using System.Text;

namespace Seqodometer;

/// <summary>宣告式靜態樣板流水號編譯結果（支援日期與補零流水號）。</summary>
public sealed class SequenceTemplate
{
    private readonly IReadOnlyList<Segment> _segments;

    private SequenceTemplate(
        SequenceDefinition definition,
        SequencePeriod period,
        int minimumDigits,
        long? maxValue,
        IReadOnlyList<Segment> segments)
    {
        Definition = definition;
        Period = period;
        MinimumDigits = minimumDigits;
        MaxValue = maxValue;
        _segments = segments;
    }

    /// <summary>原始流水號定義。</summary>
    public SequenceDefinition Definition { get; }

    /// <summary>推導的計數重設期間。</summary>
    public SequencePeriod Period { get; }

    /// <summary>流水號最少顯示位數（1..19）。</summary>
    public int MinimumDigits { get; }

    /// <summary>當溢位策略為 <see cref="SequenceOverflow.Throw"/> 時的最大允許序號（含）；否則為 <c>null</c>。</summary>
    public long? MaxValue { get; }

    /// <summary>驗證並編譯靜態流水號樣板（支援 <c>{yyyy}</c>、<c>{yy}</c>、<c>{MM}</c>、<c>{dd}</c> 與 <c>{seq}</c>/<c>{seq:N}</c>）。</summary>
    /// <param name="definition">靜態流水號定義。</param>
    /// <returns>編譯完成的樣板實例。</returns>
    public static SequenceTemplate Compile(SequenceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Template);

        var template = definition.Template;
        var segments = new List<Segment>();
        var literal = new StringBuilder();
        var hasYear = false;
        var hasMonth = false;
        var hasDay = false;
        var minDigits = -1;

        for (var i = 0; i < template.Length; i++)
        {
            var c = template[i];
            if (c == '{')
            {
                if (i + 1 < template.Length && template[i + 1] == '{')
                {
                    literal.Append('{');
                    i++;
                    continue;
                }

                var close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    throw new FormatException($"Unclosed placeholder in sequence template '{template}'.");
                }

                if (literal.Length > 0)
                {
                    segments.Add(new LiteralPart(literal.ToString()));
                    literal.Clear();
                }

                var token = template[(i + 1)..close];
                switch (token)
                {
                    case "yyyy":
                        hasYear = true;
                        segments.Add(new DatePart("yyyy"));
                        break;
                    case "yy":
                        hasYear = true;
                        segments.Add(new DatePart("yy"));
                        break;
                    case "MM":
                        hasMonth = true;
                        segments.Add(new DatePart("MM"));
                        break;
                    case "dd":
                        hasDay = true;
                        segments.Add(new DatePart("dd"));
                        break;
                    case "seq":
                        if (minDigits != -1)
                        {
                            throw new FormatException($"Sequence template '{template}' must contain at most one {{seq}} placeholder.");
                        }
                        minDigits = 1;
                        segments.Add(new SeqPart(minDigits));
                        break;
                    default:
                        if (token.StartsWith("seq:", StringComparison.Ordinal)
                            && int.TryParse(token.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var width)
                            && width is >= 1 and <= 19)
                        {
                            if (minDigits != -1)
                            {
                                throw new FormatException($"Sequence template '{template}' must contain at most one {{seq}} placeholder.");
                            }
                            minDigits = width;
                            segments.Add(new SeqPart(minDigits));
                            break;
                        }

                        throw new FormatException($"Unsupported placeholder '{{{token}}}' in sequence template '{template}'.");
                }

                i = close;
            }
            else if (c == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}')
                {
                    literal.Append('}');
                    i++;
                    continue;
                }

                throw new FormatException($"Unescaped '}}' in sequence template '{template}'.");
            }
            else
            {
                literal.Append(c);
            }
        }

        if (literal.Length > 0)
        {
            segments.Add(new LiteralPart(literal.ToString()));
        }

        if (minDigits < 1)
        {
            throw new FormatException($"Sequence template '{template}' must contain a {{seq}} or {{seq:N}} placeholder.");
        }

        var cov = new DateTokenCoverage(hasYear, hasMonth, hasDay);
        var period = DateFormatAnalyzer.InferPeriod(cov);

        if ((period == SequencePeriod.Day && (!hasYear || !hasMonth || !hasDay))
            || (period == SequencePeriod.Month && (!hasYear || !hasMonth)))
        {
            throw new FormatException(
                $"Sequence template '{template}' uses date placeholders without a complete calendar hierarchy (e.g. {{MM}} or {{dd}} requires coarser year/month tokens).");
        }

        long? maxValue = definition.Overflow == SequenceOverflow.Throw
            ? ComputeThrowLimit(minDigits)
            : null;

        return new SequenceTemplate(definition, period, minDigits, maxValue, segments);
    }

    /// <summary>推導指定時間點對應的期間鍵（四位年份）。</summary>
    /// <param name="date">單次時鐘快照時間。</param>
    /// <returns>期間鍵或 <c>null</c>。</returns>
    public string? PeriodOf(DateTimeOffset date) => DateFormatAnalyzer.FormatPeriodKey(Period, date);

    /// <summary>依據時間快照與 1-based 序號渲染格式化流水號。</summary>
    /// <param name="date">單次時鐘快照時間。</param>
    /// <param name="ordinal">1-based 原子遞增序號。</param>
    /// <returns>格式化流水號字串。</returns>
    public string Render(DateTimeOffset date, long ordinal)
    {
        if (ordinal < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(ordinal), ordinal, "Sequence ordinal must be positive (1-based).");
        }

        var sb = new StringBuilder();
        foreach (var seg in _segments)
        {
            switch (seg)
            {
                case LiteralPart l:
                    sb.Append(l.Text);
                    break;
                case DatePart d:
                    sb.Append(date.ToString(d.Format, CultureInfo.InvariantCulture));
                    break;
                case SeqPart s:
                    sb.Append(ordinal.ToString(CultureInfo.InvariantCulture).PadLeft(s.Width, '0'));
                    break;
            }
        }

        return sb.ToString();
    }

    private static long ComputeThrowLimit(int digits)
    {
        if (digits >= 19)
        {
            return long.MaxValue;
        }

        long power = 1;
        for (var i = 0; i < digits; i++)
        {
            power *= 10;
        }

        return power - 1;
    }

    private abstract record Segment;
    private sealed record LiteralPart(string Text) : Segment;
    private sealed record DatePart(string Format) : Segment;
    private sealed record SeqPart(int Width) : Segment;
}

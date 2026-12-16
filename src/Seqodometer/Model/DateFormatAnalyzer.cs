using System.Globalization;

namespace Seqodometer;

internal readonly record struct DateTokenCoverage(bool HasYear, bool HasMonth, bool HasDay);

internal static class DateFormatAnalyzer
{
    public static bool TryAnalyze(string? format, out DateTokenCoverage coverage)
    {
        coverage = default;
        if (string.IsNullOrWhiteSpace(format))
        {
            return false;
        }

        // Standard single-character date/time formats
        if (format.Length == 1)
        {
            switch (format[0])
            {
                case 'd' or 'D' or 'f' or 'F' or 'g' or 'G' or 'o' or 'O' or 'r' or 'R' or 's' or 'u' or 'U':
                    coverage = new DateTokenCoverage(HasYear: true, HasMonth: true, HasDay: true);
                    return true;
                case 'y' or 'Y':
                    coverage = new DateTokenCoverage(HasYear: true, HasMonth: true, HasDay: false);
                    return true;
                case 'm' or 'M':
                    coverage = new DateTokenCoverage(HasYear: false, HasMonth: true, HasDay: true);
                    return true;
                case 't' or 'T':
                    coverage = new DateTokenCoverage(HasYear: false, HasMonth: false, HasDay: false);
                    return true;
                default:
                    return false;
            }
        }

        var hasYear = false;
        var hasMonth = false;
        var hasDay = false;

        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (c == '\\')
            {
                if (i + 1 >= format.Length)
                {
                    return false;
                }

                i++;
                continue;
            }

            if (c is '\'' or '"')
            {
                var quote = c;
                i++;
                while (i < format.Length && format[i] != quote)
                {
                    if (format[i] == '\\' && i + 1 < format.Length)
                    {
                        i += 2;
                    }
                    else
                    {
                        i++;
                    }
                }

                if (i >= format.Length)
                {
                    return false;
                }

                continue;
            }

            if (c == '%')
            {
                if (i + 1 >= format.Length)
                {
                    return false;
                }

                c = format[++i];
                switch (c)
                {
                    case 'y': hasYear = true; break;
                    case 'M': hasMonth = true; break;
                    case 'd': hasDay = true; break;
                }
                continue;
            }

            if (c is 'y' or 'M' or 'd')
            {
                var start = i;
                while (i + 1 < format.Length && format[i + 1] == c)
                {
                    i++;
                }

                var runLength = i - start + 1;
                switch (c)
                {
                    case 'y':
                        hasYear = true;
                        break;
                    case 'M':
                        hasMonth = true;
                        break;
                    case 'd' when runLength <= 2:
                        hasDay = true;
                        break;
                    // ddd / dddd represent weekday names, not calendar day identity
                }
            }
        }

        try
        {
            _ = new DateTimeOffset(2026, 10, 12, 12, 0, 0, TimeSpan.Zero)
                .ToString(format, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return false;
        }

        coverage = new DateTokenCoverage(hasYear, hasMonth, hasDay);
        return true;
    }

    public static SequencePeriod InferPeriod(DateTokenCoverage coverage)
    {
        if (coverage.HasDay)
        {
            return SequencePeriod.Day;
        }

        if (coverage.HasMonth)
        {
            return SequencePeriod.Month;
        }

        if (coverage.HasYear)
        {
            return SequencePeriod.Year;
        }

        return SequencePeriod.None;
    }

    public static string? FormatPeriodKey(SequencePeriod period, DateTimeOffset date) => period switch
    {
        SequencePeriod.None => null,
        SequencePeriod.Year => date.Year.ToString("D4", CultureInfo.InvariantCulture),
        SequencePeriod.Month => $"{date.Year:D4}-{date.Month:D2}",
        SequencePeriod.Day => $"{date.Year:D4}-{date.Month:D2}-{date.Day:D2}",
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
    };
}

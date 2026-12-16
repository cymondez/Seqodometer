using System.Globalization;

namespace Seqodometer.Tests.Localization;

public sealed class SerialMessageFormatterTests
{
    public static TheoryData<SerialValidationError> AllErrors => new()
    {
        new SerialValidationError("dispenser.name.required", []),
        new SerialValidationError("dispenser.name.too_long", [70, 64]),
        new SerialValidationError("dispenser.name.invalid_chars", ["bad name"]),
        new SerialValidationError("dispenser.display_name.too_long", [150, 128]),
        new SerialValidationError("dispenser.segments.empty", []),
        new SerialValidationError("dispenser.disks.missing", []),
        new SerialValidationError("dispenser.disks.ambiguous", []),
        new SerialValidationError("dispenser.capacity.overflow", []),
        new SerialValidationError("dispenser.start.invalid", ["ZZZ"]),
        new SerialValidationError("segment.literal.empty", []),
        new SerialValidationError("segment.date.format_invalid", ["\\"]),
        new SerialValidationError("segment.date.hierarchy_incomplete", [SequencePeriod.Day]),
        new SerialValidationError("segment.period.finer_than_date", [SequencePeriod.Month]),
        new SerialValidationError("segment.field.source_required", []),
        new SerialValidationError("segment.field.source_unknown", ["missing-src"]),
        new SerialValidationError("segment.disk.symbols_required", []),
        new SerialValidationError("segment.disk.symbol_empty", []),
        new SerialValidationError("segment.disk.symbols_duplicate", ["A"]),
    };

    [Theory]
    [MemberData(nameof(AllErrors))]
    public void Formatter_Should_Render_Both_English_And_TraditionalChinese(SerialValidationError error)
    {
        var en = new EmbeddedSerialMessageFormatter(CultureInfo.GetCultureInfo("en"));
        var zh = new EmbeddedSerialMessageFormatter(CultureInfo.GetCultureInfo("zh-Hant"));

        var enMsg = en.Format(error);
        var zhMsg = zh.Format(error);

        Assert.NotEqual(error.Code, enMsg);
        Assert.NotEqual(error.Code, zhMsg);
        Assert.DoesNotContain("{0}", enMsg, StringComparison.Ordinal);
        Assert.DoesNotContain("{0}", zhMsg, StringComparison.Ordinal);
        Assert.NotEqual(enMsg, zhMsg);
    }
}

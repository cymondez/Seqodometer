using System.Globalization;

namespace Seqodometer.Tests.Model;

public sealed class SerialTemplateTests
{
    [Fact]
    public void MixedRadix_Carry_Should_Cross_Middle_Literal_And_Field()
    {
        var def = new SerialDefinition
        {
            Name = "doc",
            Segments =
            [
                DiskSegment.Alpha,
                DiskSegment.Digit,
                DiskSegment.Digit,
                new LiteralSegment("-"),
                new FieldSegment("dept"),
                new LiteralSegment("-"),
                DiskSegment.Alpha,
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
            Start = "A00Z99",
        };

        var tpl = SerialTemplate.Compile(def);
        var fields = new Dictionary<string, SerialValue>(StringComparer.Ordinal)
        {
            ["dept"] = new("OPS"),
        };

        var now = new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal("A00-OPS-Z99", tpl.Render(now, fields, tpl.StartOffset));
        Assert.Equal("A01-OPS-A00", tpl.Render(now, fields, tpl.StartOffset + 1));
    }

    [Fact]
    public void Dfs_ParseOffset_Should_Backtrack_On_Overlapping_MultiChar_Custom_Symbols()
    {
        var def = new SerialDefinition
        {
            Name = "custom-backtrack",
            Segments =
            [
                DiskSegment.Custom("A", "AB"),
                DiskSegment.Digit,
            ],
            Start = "AB1",
        };

        var tpl = SerialTemplate.Compile(def);
        // Expected offset: symbol 1 ("AB") * 10 + 1 ("1") = 11
        Assert.Equal(11L, tpl.StartOffset);
        Assert.Equal(20L, tpl.Capacity);
        Assert.Equal(9L, tpl.RemainingCapacity);

        var now = DateTimeOffset.UtcNow;
        var emptyFields = new Dictionary<string, SerialValue>();
        Assert.Equal("AB1", tpl.Render(now, emptyFields, tpl.StartOffset));
        Assert.Equal("AB2", tpl.Render(now, emptyFields, tpl.StartOffset + 1));
    }

    [Fact]
    public void Capacity_Multiplication_Overflow_Should_Produce_Validation_Error()
    {
        var def = new SerialDefinition
        {
            Name = "huge",
            Segments = Enumerable.Range(0, 20).Select(_ => (SerialSegment)DiskSegment.Digit).ToArray(),
        };

        var errors = SerialDefinitionValidator.Validate(def);
        Assert.Contains(errors, e => e.Code == "dispenser.capacity.overflow");
    }

    [Theory]
    [InlineData("MMdd", null, "segment.date.hierarchy_incomplete")]
    [InlineData("dd", null, "segment.date.hierarchy_incomplete")]
    [InlineData("yyyyMM", SequencePeriod.Day, "segment.period.finer_than_date")]
    [InlineData("yyyy", SequencePeriod.Month, "segment.period.finer_than_date")]
    [InlineData("ddd-MM", SequencePeriod.Month, "segment.period.finer_than_date")]
    [InlineData("'yyyy'-MM", SequencePeriod.Month, "segment.period.finer_than_date")]
    public void Incomplete_Date_Hierarchy_Or_Finer_Period_Should_Fail_Validation(
        string dateFormat,
        SequencePeriod? explicitPeriod,
        string expectedErrorCode)
    {
        var def = new SerialDefinition
        {
            Name = "bad-date",
            Period = explicitPeriod,
            Segments =
            [
                new DateSegment(dateFormat),
                DiskSegment.Digit,
            ],
        };

        var errors = SerialDefinitionValidator.Validate(def);
        Assert.Contains(errors, e => e.Code == expectedErrorCode);
    }

    [Fact]
    public void Coarser_Explicit_Period_Than_Displayed_Date_Should_Be_Allowed()
    {
        var def = new SerialDefinition
        {
            Name = "yearly-daily-display",
            Period = SequencePeriod.Year,
            Segments =
            [
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        };

        var tpl = SerialTemplate.Compile(def);
        Assert.Equal(SequencePeriod.Year, tpl.Period);
        Assert.Equal("2026", tpl.PeriodOf(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero)));
    }

    [Fact]
    public void Quoted_Weekdays_And_Minutes_Should_Not_Be_Misread_As_Calendar_Units()
    {
        var def = new SerialDefinition
        {
            Name = "weekday-test",
            Segments =
            [
                new DateSegment("yyyyMM'-'ddd'-'HHmm"),
                DiskSegment.Digit,
            ],
        };

        var tpl = SerialTemplate.Compile(def);
        // 'yyyyMM' + weekday 'ddd' + hour/minute 'HHmm': finest calendar unit is Month (not Day!)
        Assert.Equal(SequencePeriod.Month, tpl.Period);
        Assert.Equal("2026-10", tpl.PeriodOf(new DateTimeOffset(2026, 10, 12, 9, 5, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void StructureHash_Should_Ignore_Literals_DateFormat_And_NonKeyFields_But_Split_On_Structural_Changes()
    {
        var baseDef = new SerialDefinition
        {
            Name = "wo",
            Segments =
            [
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                new FieldSegment("plant", InKey: false),
                new FieldSegment("machine", InKey: true),
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        };

        var formattingChange = baseDef with
        {
            Segments =
            [
                new DateSegment("yyyy/MM/dd"),
                new LiteralSegment("/"),
                new FieldSegment("plant", InKey: false),
                new FieldSegment("machine", InKey: true),
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        };

        var diskChange = baseDef with
        {
            Segments =
            [
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                new FieldSegment("plant", InKey: false),
                new FieldSegment("machine", InKey: true),
                DiskSegment.Alpha,
                DiskSegment.Digit,
            ],
        };

        var startChange = baseDef with { Start = "10" };

        var tBase = SerialTemplate.Compile(baseDef);
        var tFmt = SerialTemplate.Compile(formattingChange);
        var tDisk = SerialTemplate.Compile(diskChange);
        var tStart = SerialTemplate.Compile(startChange);

        Assert.Equal(tBase.StructureHash, tFmt.StructureHash);
        Assert.NotEqual(tBase.StructureHash, tDisk.StructureHash);
        Assert.NotEqual(tBase.StructureHash, tStart.StructureHash);

        var maxLenDef = baseDef with { Name = new string('n', SerialDefinition.MaxNameLength) };
        var tMax = SerialTemplate.Compile(maxLenDef);
        var counterName = tMax.CounterName(new Dictionary<string, SerialValue>(StringComparer.Ordinal)
        {
            ["machine"] = new("machine-guid-very-long-key-value-1234567890", "M01"),
        });

        Assert.True(counterName.Length <= SequenceNumberLimits.NameLength);
    }

    [Fact]
    public async Task Single_Clock_Snapshot_Should_Align_Period_And_Rendered_Date_Across_Midnight()
    {
        var clock = new QueueClock(
            new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero),
            new DateTimeOffset(2027, 01, 01, 00, 00, 00, TimeSpan.Zero));

        var def = new SerialDefinition
        {
            Name = "midnight",
            Segments =
            [
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        };

        using var runtime = SeqodometerRuntime.Create(o => o
            .UseClock(clock)
            .DefineDispenser(def)
            .UseInMemoryStores());

        var dispenser = await runtime.DispenserFactory.GetAsync("midnight");
        Assert.Equal("20261231-00", await dispenser.NextAsync());
        Assert.Equal("20270101-00", await dispenser.NextAsync());
    }

    private sealed class QueueClock(params DateTimeOffset[] timestamps) : ISerialClock
    {
        private readonly Queue<DateTimeOffset> _queue = new(timestamps);

        public ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default)
            => ValueTask.FromResult(_queue.Dequeue());
    }
}

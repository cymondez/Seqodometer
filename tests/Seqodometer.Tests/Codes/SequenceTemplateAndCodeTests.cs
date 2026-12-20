namespace Seqodometer.Tests.Codes;

public sealed class SequenceTemplateAndCodeTests
{
    [Fact]
    public async Task Widen_Overflow_Should_Advance_Beyond_Configured_Digit_Width()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero));
        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseClock(clock)
            .ConfigureSequence("member", "M-{{ID}}-{yyyy}-{seq:2}", SequenceOverflow.Widen)
            .UseInMemoryStores());

        for (var i = 1; i <= 99; i++)
        {
            var expected = $"M-{{ID}}-2026-{i:D2}";
            Assert.Equal(expected, await runtime.CodeGenerator.NextAsync("member"));
        }

        Assert.Equal("M-{ID}-2026-100", await runtime.CodeGenerator.NextAsync("member"));
    }

    [Fact]
    public async Task Throw_Overflow_Should_Reject_Without_Consuming_Counter()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero));
        var counter = new SpyCounterRepository();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseClock(clock)
            .UseCounterRepository(counter)
            .ConfigureSequence("ticket", "T-{yyyy}{MM}-{seq:1}", SequenceOverflow.Throw));

        for (var i = 1; i <= 9; i++)
        {
            Assert.Equal($"T-202604-{i}", await runtime.CodeGenerator.NextAsync("ticket"));
        }

        await Assert.ThrowsAsync<SequenceOverflowException>(() => runtime.CodeGenerator.NextAsync("ticket"));
        Assert.Equal(9L, counter.LastSuccessValue);
    }

    [Fact]
    public void SequenceTemplate_With_19_Digits_And_Throw_Should_Use_Int64_MaxValue_Without_Overflow()
    {
        var compiled = SequenceTemplate.Compile(new SequenceDefinition("big", "B-{seq:19}", SequenceOverflow.Throw));
        Assert.Equal(long.MaxValue, compiled.MaxValue);
    }

    [Theory]
    [InlineData("X-{MM}-{seq:4}")]
    [InlineData("X-{dd}-{seq:4}")]
    [InlineData("X-{yyyy}-{dd}-{seq:4}")]
    public void Incomplete_Hierarchy_Template_Should_Throw_FormatException(string template)
    {
        Assert.Throws<FormatException>(() => SequenceTemplate.Compile(new SequenceDefinition("bad", template)));
    }

    private sealed class FixedClock(DateTimeOffset now) : ISerialClock
    {
        public ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default) => ValueTask.FromResult(now);
    }

    private sealed class SpyCounterRepository : ISequenceCounterRepository
    {
        private readonly InMemorySequenceCounterRepository _inner = new();
        public long LastSuccessValue { get; private set; }
        public bool IsNativelyAtomic => _inner.IsNativelyAtomic;

        public async Task<long?> TryNextAsync(SequenceCounterKey key, long? maxValue = null, CancellationToken ct = default)
        {
            var next = await _inner.TryNextAsync(key, maxValue, ct);
            if (next.HasValue)
            {
                LastSuccessValue = next.Value;
            }
            return next;
        }
    }
}

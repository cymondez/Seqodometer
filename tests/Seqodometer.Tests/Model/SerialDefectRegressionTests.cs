using System.Collections;
using System.Reflection;

namespace Seqodometer.Tests.Model;

public sealed class SerialDefectRegressionTests
{
    [Theory]
    [InlineData("a:b")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a?b")]
    [InlineData("a#b")]
    [InlineData("a b")]
    public void Name_With_Colon_Slash_Query_Or_Whitespace_Should_Fail_Validation(string invalidName)
    {
        var def = new SerialDefinition
        {
            Name = invalidName,
            Segments = [DiskSegment.Digit],
        };

        var errors = SerialDefinitionValidator.Validate(def);
        Assert.Contains(errors, e => e.Code == "dispenser.name.invalid_chars");
    }

    [Theory]
    [InlineData("work-order")]
    [InlineData("a.b_c-1")]
    public void Name_With_Allowed_Ascii_Chars_Should_Pass_Validation(string validName)
    {
        var def = new SerialDefinition
        {
            Name = validName,
            Segments = [DiskSegment.Digit],
        };

        var errors = SerialDefinitionValidator.Validate(def);
        Assert.Empty(errors);
    }

    [Fact]
    public void Ambiguous_MultiChar_Custom_Disks_Should_Fail_Validation()
    {
        var ambiguous1 = new SerialDefinition
        {
            Name = "amb1",
            Segments = [DiskSegment.Custom("A", "AB"), DiskSegment.Custom("BC", "C")],
        };

        var ambiguous2 = new SerialDefinition
        {
            Name = "amb2",
            Segments = [DiskSegment.Custom("1", "11"), DiskSegment.Custom("1", "11")],
        };

        Assert.Contains(SerialDefinitionValidator.Validate(ambiguous1), e => e.Code == "dispenser.disks.ambiguous");
        Assert.Contains(SerialDefinitionValidator.Validate(ambiguous2), e => e.Code == "dispenser.disks.ambiguous");

        // Overlapping prefix on disk 0 ("A", "AB") followed by uniform-length Digit disk ("0".."9") is unambiguous.
        var unambiguous = new SerialDefinition
        {
            Name = "ok",
            Segments = [DiskSegment.Custom("A", "AB"), DiskSegment.Digit],
        };
        Assert.Empty(SerialDefinitionValidator.Validate(unambiguous));
    }

    [Fact]
    public async Task DistributedLockGuard_Should_Not_Collide_Between_Null_Scope_And_Underscore_Scope()
    {
        var spyLock = new SpyDistributedLock(new LocalDistributedLock());
        var scopeAccessor = new AsyncLocalSerialScopeAccessor();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseCounterRepository(new NonAtomicCounterRepository())
            .UseDistributedLock(spyLock, l => l.KeyPrefix = "p:")
            .UseScopeAccessor(scopeAccessor));

        var def = new SerialDefinition
        {
            Name = "inv",
            Segments = [DiskSegment.Digit, DiskSegment.Digit],
        };

        // Scope = null (global)
        await runtime.DispenserManager.SaveAsync(def);
        var dGlobal = await runtime.DispenserFactory.GetAsync("inv");
        _ = await dGlobal.NextAsync();

        // Scope = "_" (literal underscore scope)
        using (scopeAccessor.BeginScope("_"))
        {
            await runtime.DispenserManager.SaveAsync(def);
            var dUnderscore = await runtime.DispenserFactory.GetAsync("inv");
            _ = await dUnderscore.NextAsync();
        }

        var keys = spyLock.AcquiredKeys.ToArray();
        Assert.Equal(4, keys.Length);
        Assert.NotEqual(keys[0], keys[2]); // definition lock key (global vs "_")
        Assert.NotEqual(keys[1], keys[3]); // counter lock key (global vs "_")
    }

    [Fact]
    public async Task LocalDistributedLock_Should_Evict_Idle_Lock_Entries_After_Release()
    {
        var locker = new LocalDistributedLock();

        for (var i = 0; i < 500; i++)
        {
            await using var handle = await locker.TryAcquireAsync($"key-{i}", TimeSpan.FromSeconds(1));
            Assert.NotNull(handle);
        }

        var dictFields = typeof(LocalDistributedLock)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(static f => typeof(IDictionary).IsAssignableFrom(f.FieldType))
            .ToArray();

        Assert.NotEmpty(dictFields);
        foreach (var field in dictFields)
        {
            var dict = Assert.IsAssignableFrom<IDictionary>(field.GetValue(locker));
            Assert.Empty(dict);
        }
    }

    [Fact]
    public async Task CachingSerialDefinitionRepository_Should_Bound_Cache_Size_And_Sweep_Expired_Entries()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        var cache = new CachingSerialDefinitionRepository(
            new InMemorySerialDefinitionRepository(),
            TimeSpan.FromSeconds(30),
            fakeTime);

        for (var i = 0; i < 2500; i++)
        {
            _ = await cache.FindAsync($"missing-{i}");
        }

        var dictFields = typeof(CachingSerialDefinitionRepository)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(static f => typeof(IDictionary).IsAssignableFrom(f.FieldType))
            .ToArray();

        Assert.NotEmpty(dictFields);
        var totalBeforeExpiry = dictFields.Sum(f => ((IDictionary)f.GetValue(cache)!).Count);
        Assert.True(totalBeforeExpiry <= 1024, $"Expected bounded cache <= 1024 entries, got {totalBeforeExpiry}.");

        fakeTime.Advance(TimeSpan.FromSeconds(31));
        _ = await cache.FindAsync("after-expiry");

        var itemDictField = dictFields.First(static f => f.Name.Contains("item", StringComparison.OrdinalIgnoreCase));
        var itemCountAfterSweep = ((IDictionary)itemDictField.GetValue(cache)!).Count;
        Assert.True(itemCountAfterSweep <= 1, $"Expected expired entries swept, leaving <= 1 entry, got {itemCountAfterSweep}.");
    }

    [Fact]
    public async Task ValidateAsync_Preview_Should_Not_Invoke_ListAsync_On_Listable_ContextValueSource()
    {
        var source = new ExplodingListContextValueSource();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .AddContextValue("machine", "Machine", () => source, isListable: true)
            .UseInMemoryStores());

        var result = await runtime.DispenserManager.ValidateAsync(new SerialDefinition
        {
            Name = "wo",
            Segments =
            [
                new FieldSegment("machine"),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        });

        Assert.True(result.IsValid);
        Assert.Equal(0, source.ListCallCount);
        Assert.Equal(["Machine-00", "Machine-01", "Machine-02"], result.Samples);
    }

    private sealed class ExplodingListContextValueSource : IListableContextValueSource
    {
        public int ListCallCount { get; private set; }

        public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
            => Task.FromResult(new SerialValue("m-01", "M01"));

        public Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
        {
            ListCallCount++;
            throw new InvalidOperationException("Preview validation should not call ListAsync.");
        }
    }

    private sealed class NonAtomicCounterRepository : ISequenceCounterRepository
    {
        private readonly Dictionary<SequenceCounterKey, long> _counts = new();

        public Task<long?> TryNextAsync(SequenceCounterKey key, long? maxValue = null, CancellationToken ct = default)
        {
            var next = _counts.GetValueOrDefault(key) + 1;
            _counts[key] = next;
            return Task.FromResult<long?>(next);
        }
    }

    private sealed class SpyDistributedLock(IDistributedLock inner) : IDistributedLock
    {
        public List<string> AcquiredKeys { get; } = [];

        public Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
        {
            AcquiredKeys.Add(name);
            return inner.TryAcquireAsync(name, timeout, ct);
        }
    }

    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}

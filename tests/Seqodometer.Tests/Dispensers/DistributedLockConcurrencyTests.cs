using System.Collections.Concurrent;

namespace Seqodometer.Tests.Dispensers;

public sealed class DistributedLockConcurrencyTests
{
    [Fact]
    public async Task LocalDistributedLock_Should_Serialize_Racy_NonAtomic_Counter_Across_24_Workers()
    {
        var racyCounter = new DeliberatelyRacyCounterRepository();
        var spyLock = new SpyDistributedLock(new LocalDistributedLock());

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseCounterRepository(racyCounter)
            .UseDistributedLock(spyLock, l => l.KeyPrefix = "app:")
            .DefineDispenser(new SerialDefinition
            {
                Name = "concurrent",
                Segments = [DiskSegment.Digit, DiskSegment.Digit],
            }));

        var dispenser = await runtime.DispenserFactory.GetAsync("concurrent");
        var tasks = Enumerable.Range(0, 24).Select(_ => dispenser.NextAsync()).ToArray();
        var issued = await Task.WhenAll(tasks);

        Assert.Equal(24, issued.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            Enumerable.Range(0, 24).Select(static i => i.ToString("D2")).ToArray(),
            issued.OrderBy(static s => s, StringComparer.Ordinal).ToArray());

        Assert.Equal(24, spyLock.AcquiredKeys.Count);
        Assert.All(spyLock.AcquiredKeys, k => Assert.StartsWith("app:cnt:g:", k, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Save_And_Delete_Should_Acquire_Definition_Lock_Key()
    {
        var spyLock = new SpyDistributedLock(new LocalDistributedLock());
        var scopeAccessor = new AsyncLocalSerialScopeAccessor();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseDistributedLock(spyLock, l => l.KeyPrefix = "seq:")
            .UseScopeAccessor(scopeAccessor)
            .UseInMemoryStores());

        using (scopeAccessor.BeginScope("plant-a"))
        {
            await runtime.DispenserManager.SaveAsync(new SerialDefinition
            {
                Name = "inv",
                Segments = [DiskSegment.Digit],
            });
            await runtime.DispenserManager.DeleteAsync("inv");
        }

        Assert.Equal(2, spyLock.AcquiredKeys.Count);
        Assert.All(spyLock.AcquiredKeys, k => Assert.Equal("seq:def:s:7:plant-a:3:inv", k));
    }

    [Fact]
    public async Task NativeAtomic_Repository_Should_Bypass_DistributedLock_On_NextAsync()
    {
        var spyLock = new SpyDistributedLock(new LocalDistributedLock());

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseDistributedLock(spyLock)
            .UseCounterRepository(new InMemorySequenceCounterRepository())
            .DefineDispenser(new SerialDefinition
            {
                Name = "fast",
                Segments = [DiskSegment.Digit, DiskSegment.Digit],
            }));

        var dispenser = await runtime.DispenserFactory.GetAsync("fast");
        Assert.Equal("00", await dispenser.NextAsync());
        Assert.Equal("01", await dispenser.NextAsync());

        // InMemorySequenceCounterRepository reports IsNativelyAtomic == true -> zero lock RTTs
        Assert.Empty(spyLock.AcquiredKeys);
    }

    [Fact]
    public async Task Lock_Acquisition_Timeout_Should_Throw_TimeoutException()
    {
        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseCounterRepository(new DeliberatelyRacyCounterRepository())
            .UseDistributedLock(new AlwaysBusyDistributedLock(), l => l.AcquireTimeout = TimeSpan.FromMilliseconds(5))
            .DefineDispenser(new SerialDefinition
            {
                Name = "blocked",
                Segments = [DiskSegment.Digit],
            }));

        var dispenser = await runtime.DispenserFactory.GetAsync("blocked");
        await Assert.ThrowsAsync<TimeoutException>(() => dispenser.NextAsync());
    }

    private sealed class DeliberatelyRacyCounterRepository : ISequenceCounterRepository
    {
        private long _value;

        public async Task<long?> TryNextAsync(SequenceCounterKey key, long? maxValue = null, CancellationToken ct = default)
        {
            // Deliberately non-atomic read -> delay -> write to prove IDistributedLock prevents lost updates
            var read = _value;
            if (maxValue.HasValue && read >= maxValue.Value)
            {
                return null;
            }

            await Task.Delay(1, ct);
            _value = read + 1;
            return _value;
        }
    }

    private sealed class SpyDistributedLock(IDistributedLock inner) : IDistributedLock
    {
        public ConcurrentQueue<string> AcquiredKeys { get; } = new();

        public async Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
        {
            AcquiredKeys.Enqueue(name);
            return await inner.TryAcquireAsync(name, timeout, ct);
        }
    }

    private sealed class AlwaysBusyDistributedLock : IDistributedLock
    {
        public Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
            => Task.FromResult<IDistributedLockHandle?>(null);
    }
}

namespace Seqodometer.Tests.Runtime;

public sealed class SeqodometerRuntimeTests
{
    private enum OrderType { Sale, Return }

    [Fact]
    public async Task Pure_CSharp_Runtime_Should_Support_Static_Sequences_JsonSource_And_EnumCodeSet()
    {
        const string configJson = """
            {
              "order": {
                "segments": [
                  { "type": "field", "source": "order-type", "inKey": true },
                  { "type": "literal", "text": "-" },
                  { "type": "disk", "kind": "digit" },
                  { "type": "disk", "kind": "digit" }
                ],
                "start": "01"
              }
            }
            """;

        await using var runtime = SeqodometerRuntime.Create(o => o
            .ConfigureSequence("member", "M-{yyyy}-{seq:4}")
            .AddCodeSet<OrderType>("order-type", "Order Type", t => t == OrderType.Sale ? "S" : "R")
            .UseDefinitionSource(new JsonSerialDefinitionSource(configJson))
            .UseClock(new FixedClock(new DateTimeOffset(2026, 5, 20, 9, 0, 0, TimeSpan.Zero)))
            .UseInMemoryStores());

        Assert.Equal("M-2026-0001", await runtime.CodeGenerator.NextAsync("member"));

        var orderDispenser = await runtime.DispenserFactory.GetAsync("order");
        var sale1 = await orderDispenser.NextAsync(new Dictionary<string, object?> { ["order-type"] = OrderType.Sale });
        var ret1 = await orderDispenser.NextAsync(new Dictionary<string, object?> { ["order-type"] = "Return" });
        var sale2 = await orderDispenser.NextAsync(new Dictionary<string, object?> { ["order-type"] = "Sale" });

        Assert.Equal("S-01", sale1);
        Assert.Equal("R-01", ret1);
        Assert.Equal("S-02", sale2);
    }

    [Fact]
    public void RequireDistributedLock_With_Default_LocalDistributedLock_Should_Fail_Fast()
    {
        Assert.Throws<InvalidOperationException>(() =>
            SeqodometerRuntime.Create(o => o
                .ConfigureLocking(l => l.RequireDistributedLock = true)
                .UseInMemoryStores()));
    }

    [Fact]
    public void RequireDistributedLock_With_Custom_DistributedLock_Should_Succeed()
    {
        using var runtime = SeqodometerRuntime.Create(o => o
            .UseDistributedLock(new FakeExternalDistributedLock(), l => l.RequireDistributedLock = true)
            .UseInMemoryStores());

        Assert.IsType<FakeExternalDistributedLock>(runtime.DistributedLock);
    }

    private sealed class FixedClock(DateTimeOffset now) : ISerialClock
    {
        public ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default) => ValueTask.FromResult(now);
    }

    private sealed class FakeExternalDistributedLock : IDistributedLock
    {
        public Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
            => Task.FromResult<IDistributedLockHandle?>(new DummyHandle());

        private sealed class DummyHandle : IDistributedLockHandle
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

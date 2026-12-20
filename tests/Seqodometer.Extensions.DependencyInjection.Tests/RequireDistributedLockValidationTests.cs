using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Seqodometer.Extensions.DependencyInjection.Tests;

public sealed class RequireDistributedLockValidationTests
{
    [Fact]
    public async Task RequireDistributedLock_Should_Fail_When_Default_LocalDistributedLock_Is_Active()
    {
        var services = new ServiceCollection();
        services.AddSeqodometer(o => o
            .ConfigureLocking(l => l.RequireDistributedLock = true)
            .UseInMemoryStores());

        await using var sp = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<SeqodometerLockingOptions>>().Value);

        await using var scope = sp.CreateAsyncScope();
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ISerialDispenserFactory>());
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ISerialDispenserManager>());
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ISequenceCodeGenerator>());
    }

    [Fact]
    public async Task RequireDistributedLock_Should_Succeed_When_Custom_Lock_Is_Registered()
    {
        var services = new ServiceCollection();
        services.AddSeqodometer(o => o
            .DefineSequence("seq", "S-{seq:3}")
            .UseDistributedLock<FakeClusterLock>(l => l.RequireDistributedLock = true)
            .UseInMemoryStores());

        await using var sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();

        var gen = scope.ServiceProvider.GetRequiredService<ISequenceCodeGenerator>();
        Assert.Equal("S-001", await gen.NextAsync("seq"));
    }

    private sealed class FakeClusterLock : IDistributedLock
    {
        public Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
            => Task.FromResult<IDistributedLockHandle?>(new Handle());

        private sealed class Handle : IDistributedLockHandle
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

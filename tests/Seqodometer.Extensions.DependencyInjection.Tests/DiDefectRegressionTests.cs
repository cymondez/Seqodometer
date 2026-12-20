using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Seqodometer.Extensions.DependencyInjection.Tests;

public sealed class DiDefectRegressionTests
{
    [Fact]
    public async Task UseDistributedLock_Scoped_Should_Work_With_ValidateScopes_And_ValidateOnBuild()
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedMarker>();
        services.AddSeqodometer(o => o
            .DefineSequence("s", "S-{seq:3}")
            .UseDistributedLock<ScopedFakeClusterLock>(
                l => l.RequireDistributedLock = true,
                ServiceLifetime.Scoped)
            .UseInMemoryStores());

        await using var sp = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        });

        _ = sp.GetRequiredService<IOptions<SeqodometerLockingOptions>>().Value;

        await using var scope = sp.CreateAsyncScope();
        var gen = scope.ServiceProvider.GetRequiredService<ISequenceCodeGenerator>();
        Assert.Equal("S-001", await gen.NextAsync("s"));
    }

    [Fact]
    public async Task Multiple_AddSeqodometer_Calls_Should_Compose_Sequences_ValueSources_And_Preserve_SectionPath()
    {
        var services = new ServiceCollection();
        services.AddSeqodometer(o => o
            .DefineSequence("s1", "A-{seq:3}")
            .AddCodeSet("c1", "C1", new SerialCodeSetMember("k1", "V1"))
            .ConfigureOptions(c => c.ConfigurationSectionPath = "MyApp:Serials")
            .UseInMemoryStores());

        services.AddSeqodometer(o => o
            .DefineSequence("s2", "B-{seq:3}")
            .AddCodeSet("c2", "C2", new SerialCodeSetMember("k2", "V2")));

        await using var sp = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        });

        var cfgOpts = sp.GetRequiredService<IOptions<SeqodometerConfigurationOptions>>().Value;
        Assert.Equal("MyApp:Serials", cfgOpts.ConfigurationSectionPath);

        await using var scope = sp.CreateAsyncScope();
        var gen = scope.ServiceProvider.GetRequiredService<ISequenceCodeGenerator>();
        Assert.Equal("A-001", await gen.NextAsync("s1"));
        Assert.Equal("B-001", await gen.NextAsync("s2"));

        var mgr = scope.ServiceProvider.GetRequiredService<ISerialDispenserManager>();
        var catalog = await mgr.GetCatalogAsync();
        Assert.Contains(catalog.ValueSources, v => v.Name == "c1");
        Assert.Contains(catalog.ValueSources, v => v.Name == "c2");
    }

    [Fact]
    public async Task UseClock_UseScopeAccessor_UseDistributedLock_Should_Resolve_Concrete_Type_As_Same_Instance()
    {
        var services = new ServiceCollection();
        services.AddSeqodometer(o => o
            .UseClock<StubClock>()
            .UseScopeAccessor<StubScopeAccessor>()
            .UseDistributedLock<StubLock>()
            .UseInMemoryStores());

        await using var sp = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        });

        var concreteClock = sp.GetRequiredService<StubClock>();
        var ifaceClock = sp.GetRequiredService<ISerialClock>();
        Assert.Same(concreteClock, ifaceClock);

        var concreteAccessor = sp.GetRequiredService<StubScopeAccessor>();
        var ifaceAccessor = sp.GetRequiredService<ISerialScopeAccessor>();
        Assert.Same(concreteAccessor, ifaceAccessor);

        var concreteLock = sp.GetRequiredService<StubLock>();
        var ifaceLock = sp.GetRequiredService<IDistributedLock>();
        Assert.Same(concreteLock, ifaceLock);

        // Pre-registered concrete singleton should also bind cleanly to ISerialClock
        var services2 = new ServiceCollection();
        services2.AddSingleton<StubClock>();
        services2.AddSeqodometer(o => o.UseClock<StubClock>().UseInMemoryStores());
        await using var sp2 = services2.BuildServiceProvider();
        Assert.Same(sp2.GetRequiredService<StubClock>(), sp2.GetRequiredService<ISerialClock>());
    }

    [Fact]
    public async Task ConfigurationSerialDefinitionSource_Should_Preserve_BooleanLooking_Strings_And_Reject_Gapped_Array_Indices()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Seqodometer:Dispensers:bool-lit:segments:0:type"] = "literal",
            ["Seqodometer:Dispensers:bool-lit:segments:0:text"] = "true",
            ["Seqodometer:Dispensers:bool-lit:segments:1:type"] = "field",
            ["Seqodometer:Dispensers:bool-lit:segments:1:source"] = "flag",
            ["Seqodometer:Dispensers:bool-lit:segments:1:inKey"] = "true",
            ["Seqodometer:Dispensers:bool-lit:segments:2:type"] = "disk",
            ["Seqodometer:Dispensers:bool-lit:segments:2:kind"] = "custom",
            ["Seqodometer:Dispensers:bool-lit:segments:2:symbols:0"] = "true",
            ["Seqodometer:Dispensers:bool-lit:segments:2:symbols:1"] = "false",

            // Index 1 skipped -> gapped indices must NOT deserialize silently as array
            ["Seqodometer:Dispensers:gapped:segments:0:type"] = "disk",
            ["Seqodometer:Dispensers:gapped:segments:0:kind"] = "digit",
            ["Seqodometer:Dispensers:gapped:segments:2:type"] = "disk",
            ["Seqodometer:Dispensers:gapped:segments:2:kind"] = "digit",
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configValues)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSeqodometer(o => o
            .AddCodeSet("flag", "Flag", new SerialCodeSetMember("y", "Y"))
            .UseInMemoryStores());

        await using var sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();

        var factory = scope.ServiceProvider.GetRequiredService<ISerialDispenserFactory>();
        var disp = await factory.GetAsync("bool-lit");
        Assert.Equal("trueYtrue", await disp.NextAsync(new Dictionary<string, object?> { ["flag"] = "y" }));
        Assert.Equal("trueYfalse", await disp.NextAsync(new Dictionary<string, object?> { ["flag"] = "y" }));

        var info = await scope.ServiceProvider.GetRequiredService<ISerialDispenserManager>().GetAsync("bool-lit");
        var fieldSeg = Assert.IsType<FieldSegment>(info!.Definition.Segments[1]);
        Assert.True(fieldSeg.InKey);

        var source = scope.ServiceProvider.GetRequiredService<ISerialDefinitionSource>();
        await Assert.ThrowsAsync<JsonException>(() => source.FindAsync("gapped"));
    }

    private sealed class ScopedMarker
    {
        public string Tag { get; } = "scoped-ok";
    }

    private sealed class ScopedFakeClusterLock(ScopedMarker marker) : IDistributedLock
    {
        public Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
        {
            _ = marker.Tag;
            return Task.FromResult<IDistributedLockHandle?>(new Handle());
        }

        private sealed class Handle : IDistributedLockHandle
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class StubClock : ISerialClock
    {
        public ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default)
            => ValueTask.FromResult(new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero));
    }

    private sealed class StubScopeAccessor : ISerialScopeAccessor
    {
        public string? CurrentScope => null;
    }

    private sealed class StubLock : IDistributedLock
    {
        public Task<IDistributedLockHandle?> TryAcquireAsync(string name, TimeSpan timeout = default, CancellationToken ct = default)
            => Task.FromResult<IDistributedLockHandle?>(new Handle());

        private sealed class Handle : IDistributedLockHandle
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

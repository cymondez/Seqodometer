using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer.Extensions.DependencyInjection.Tests;

public sealed class DiRegistrationAndConfigurationTests
{
    [Fact]
    public async Task IConfiguration_C_Tier_And_S_Tier_Override_And_Scoped_ContextValue_Should_Work()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Seqodometer:Dispensers:order:displayName"] = "Config Order",
            ["Seqodometer:Dispensers:order:segments:0:type"] = "field",
            ["Seqodometer:Dispensers:order:segments:0:source"] = "plant",
            ["Seqodometer:Dispensers:order:segments:1:type"] = "literal",
            ["Seqodometer:Dispensers:order:segments:1:text"] = "-",
            ["Seqodometer:Dispensers:order:segments:2:type"] = "disk",
            ["Seqodometer:Dispensers:order:segments:2:kind"] = "digit",
            ["Seqodometer:Dispensers:order:segments:3:type"] = "disk",
            ["Seqodometer:Dispensers:order:segments:3:kind"] = "digit",
            ["Seqodometer:Dispensers:json-order"] = """
                {
                  "segments": [
                    { "type": "literal", "text": "JSON-" },
                    { "type": "disk", "kind": "digit" },
                    { "type": "disk", "kind": "digit" }
                  ],
                  "start": "15"
                }
                """,
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configValues)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<ScopedPlantState>();
        services.AddSeqodometer(o => o
            .DefineSequence("member", "M-{yyyy}-{seq:4}")
            .AddContextValue<ScopedPlantValueSource>("plant", "Plant")
            .UseDefinitionCache(TimeSpan.FromMinutes(5))
            .UseInMemoryStores());

        await using var sp = services.BuildServiceProvider();

        // Scope 1: Plant = "TPE", receives C-tier "order" & "json-order"
        await using (var scope1 = sp.CreateAsyncScope())
        {
            scope1.ServiceProvider.GetRequiredService<ScopedPlantState>().Code = "TPE";
            var factory = scope1.ServiceProvider.GetRequiredService<ISerialDispenserFactory>();

            var orderDispenser = await factory.GetAsync("order");
            Assert.Equal("TPE-00", await orderDispenser.NextAsync());

            var jsonDispenser = await factory.GetAsync("json-order");
            Assert.Equal("JSON-15", await jsonDispenser.NextAsync());
        }

        // Scope 2: Plant = "KHH", fresh Scoped dependency (no captive singleton!)
        await using (var scope2 = sp.CreateAsyncScope())
        {
            scope2.ServiceProvider.GetRequiredService<ScopedPlantState>().Code = "KHH";
            var scopeAccessor = (AsyncLocalSerialScopeAccessor)scope2.ServiceProvider.GetRequiredService<ISerialScopeAccessor>();

            using (scopeAccessor.BeginScope("tenant-khh"))
            {
                var mgr = scope2.ServiceProvider.GetRequiredService<ISerialDispenserManager>();
                var factory = scope2.ServiceProvider.GetRequiredService<ISerialDispenserFactory>();

                // Save whole-tree override in tenant-khh replacing all 4 C-tier segments with 2 segments
                await mgr.SaveAsync(new SerialDefinition
                {
                    Name = "order",
                    Segments = [new LiteralSegment("KHH-"), DiskSegment.Alpha],
                });

                var overridden = await factory.GetAsync("order");
                Assert.Equal("KHH-A", await overridden.NextAsync());
            }

            // Back to global scope -> still resolves C-tier configuration
            var globalOrder = await scope2.ServiceProvider.GetRequiredService<ISerialDispenserFactory>().GetAsync("order");
            Assert.Equal("KHH-01", await globalOrder.NextAsync());
        }
    }

    private sealed class ScopedPlantState
    {
        public string Code { get; set; } = "NONE";
    }

    private sealed class ScopedPlantValueSource(ScopedPlantState state) : IContextValueSource
    {
        public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
            => Task.FromResult(new SerialValue("plant-key", state.Code));
    }
}

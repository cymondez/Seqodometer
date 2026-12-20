namespace Seqodometer.Tests.Layers;

public sealed class SerialDefinitionResolverTests
{
    [Fact]
    public async Task FourTier_Resolution_Should_Perform_WholeTree_Replacement_Not_Partial_Merge()
    {
        var repo = new InMemorySerialDefinitionRepository();

        var globalDef = new SerialDefinition
        {
            Name = "order",
            Segments =
            [
                new LiteralSegment("G-"),
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        };
        var tenantDef = new SerialDefinition
        {
            Name = "order",
            Segments =
            [
                new LiteralSegment("S-"),
                DiskSegment.Alpha,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        };

        await repo.SaveAsync(globalDef, scope: null);
        await repo.SaveAsync(tenantDef, scope: "tenant-1");

        var source = new DictionarySerialDefinitionSource(
        [
            new SerialDefinition { Name = "from-config", Segments = [new LiteralSegment("C-"), DiskSegment.Digit] },
            new SerialDefinition { Name = "order", Segments = [new LiteralSegment("C-IGNORED-"), DiskSegment.Digit] },
        ]);

        var codeDefaults = new Dictionary<string, SerialDefinition>(StringComparer.Ordinal)
        {
            ["from-code"] = new() { Name = "from-code", Segments = [new LiteralSegment("D-"), DiskSegment.Digit] },
            ["from-config"] = new() { Name = "from-config", Segments = [new LiteralSegment("D-IGNORED-"), DiskSegment.Digit] },
        };

        var resolver = new SerialDefinitionResolver(repo, source, codeDefaults);

        // S replaces G completely (6 segments instead of 10)
        var effectiveTenant = await resolver.ResolveEffectiveAsync("order", "tenant-1");
        Assert.NotNull(effectiveTenant);
        Assert.Equal(6, effectiveTenant!.Segments.Count);
        Assert.Equal(new LiteralSegment("S-"), effectiveTenant.Segments[0]);

        // G replaces C and D completely
        var effectiveGlobal = await resolver.ResolveEffectiveAsync("order", null);
        Assert.Equal(10, effectiveGlobal!.Segments.Count);

        // C replaces D completely
        var effectiveC = await resolver.ResolveEffectiveAsync("from-config", "tenant-1");
        Assert.Equal(new LiteralSegment("C-"), effectiveC!.Segments[0]);

        // D fallback
        var effectiveD = await resolver.ResolveEffectiveAsync("from-code", "tenant-1");
        Assert.Equal(new LiteralSegment("D-"), effectiveD!.Segments[0]);
    }

    [Fact]
    public async Task CachingSerialDefinitionRepository_Should_Hit_Expire_And_Invalidate_On_Save_And_Delete()
    {
        var fakeTime = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var inner = new CountingDefinitionRepository();
        var cached = new CachingSerialDefinitionRepository(inner, TimeSpan.FromMinutes(5), fakeTime);

        var def1 = new SerialDefinition { Name = "doc", Segments = [new LiteralSegment("A"), DiskSegment.Digit] };
        await cached.SaveAsync(def1);

        Assert.Equal(def1.Name, (await cached.FindAsync("doc"))!.Name);
        Assert.Equal(def1.Name, (await cached.FindAsync("doc"))!.Name);
        Assert.Equal(1, inner.FindCalls);

        // Advance past TTL -> cache expires
        fakeTime.Advance(TimeSpan.FromMinutes(6));
        _ = await cached.FindAsync("doc");
        Assert.Equal(2, inner.FindCalls);

        // Save invalidates immediately
        var def2 = def1 with { Segments = [new LiteralSegment("B"), DiskSegment.Digit] };
        await cached.SaveAsync(def2);
        var afterSave = await cached.FindAsync("doc");
        Assert.Equal(new LiteralSegment("B"), afterSave!.Segments[0]);
        Assert.Equal(3, inner.FindCalls);

        // Delete invalidates immediately
        Assert.True(await cached.DeleteAsync("doc"));
        Assert.Null(await cached.FindAsync("doc"));
        Assert.Equal(4, inner.FindCalls);
    }

    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public void Advance(TimeSpan delta) => _now += delta;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class CountingDefinitionRepository : ISerialDefinitionRepository
    {
        private readonly InMemorySerialDefinitionRepository _inner = new();
        public int FindCalls { get; private set; }

        public Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default)
        {
            FindCalls++;
            return _inner.FindAsync(name, scope, ct);
        }

        public Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default)
            => _inner.GetListAsync(scope, ct);

        public Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default)
            => _inner.SaveAsync(definition, scope, ct);

        public Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default)
            => _inner.DeleteAsync(name, scope, ct);
    }
}

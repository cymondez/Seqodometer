namespace Seqodometer.Tests.Dispensers;

public sealed class SerialDispenserInMemoryTests
{
    [Fact]
    public async Task Dispenser_Should_Throw_SerialExhaustedException_Without_Consuming_Extra_Count()
    {
        var nonAtomicCounter = new TrackingNonEfCounterRepository();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseCounterRepository(nonAtomicCounter)
            .DefineDispenser(new SerialDefinition
            {
                Name = "limited",
                Segments = [DiskSegment.Digit],
                Start = "8",
            }));

        var dispenser = await runtime.DispenserFactory.GetAsync("limited");
        Assert.Equal("8", await dispenser.NextAsync());
        Assert.Equal("9", await dispenser.NextAsync());

        await Assert.ThrowsAsync<SerialExhaustedException>(() => dispenser.NextAsync());
        Assert.Equal(2L, nonAtomicCounter.CurrentValue);
    }

    [Fact]
    public async Task Manager_Should_Support_Catalog_Values_Validation_Preview_And_Delete_Outcomes()
    {
        var scopeAccessor = new AsyncLocalSerialScopeAccessor();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseScopeAccessor(scopeAccessor)
            .AddCodeSet("plant", "Plant",
                new SerialCodeSetMember("tpe", "TPE", "Taipei"),
                new SerialCodeSetMember("khh", "KHH", "Kaohsiung"))
            .AddContextValue("machine", "Machine", () => new MachineValueSource(), isListable: true)
            .DefineDispenser(new SerialDefinition
            {
                Name = "code-default-wo",
                Segments = [new LiteralSegment("D-"), DiskSegment.Digit, DiskSegment.Digit],
            })
            .UseInMemoryStores());

        var manager = runtime.DispenserManager;

        var catalog = await manager.GetCatalogAsync();
        Assert.Equal(3, catalog.Disks.Count);
        Assert.Contains(catalog.ValueSources, v => v.Name == "plant" && v.Kind == SerialValueSourceKind.CodeSet && v.Members!.Count == 2);
        Assert.Contains(catalog.ValueSources, v => v.Name == "machine" && v.Kind == SerialValueSourceKind.ContextValue && v.IsListable);

        var pagedPlants = await manager.ListValuesAsync("plant", new SerialValueQuery(Keyword: "Tai", Skip: 0, Take: 10));
        Assert.Equal(1, pagedPlants.TotalCount);
        Assert.Equal("TPE", pagedPlants.Items[0].Text);

        var pagedMachines = await manager.ListValuesAsync("machine", new SerialValueQuery(Skip: 1, Take: 1));
        Assert.Equal(2, pagedMachines.TotalCount);
        Assert.Equal("M02", pagedMachines.Items[0].Text);

        var invalid = await manager.ValidateAsync(new SerialDefinition { Name = "", Segments = [] });
        Assert.False(invalid.IsValid);
        Assert.NotEmpty(invalid.Messages);
        Assert.Empty(invalid.Samples);

        var candidate = new SerialDefinition
        {
            Name = "custom-wo",
            Segments =
            [
                new FieldSegment("plant", InKey: true),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
            Start = "05",
        };
        var valid = await manager.ValidateAsync(candidate);
        Assert.True(valid.IsValid);
        Assert.Equal(100L, valid.Capacity);
        Assert.Equal(["TPE-05", "TPE-06", "TPE-07"], valid.Samples);

        // Save in global layer -> Own
        await manager.SaveAsync(candidate);
        Assert.Equal(SerialDispenserOrigin.Own, (await manager.GetAsync("custom-wo"))!.Origin);

        // In tenant scope: before save -> Inherited; after save -> Overridden
        using (scopeAccessor.BeginScope("t1"))
        {
            Assert.Equal(SerialDispenserOrigin.Inherited, (await manager.GetAsync("custom-wo"))!.Origin);
            Assert.Equal(SerialDeleteOutcome.Inherited, await manager.DeleteAsync("custom-wo"));

            await manager.SaveAsync(candidate with { Start = "10" });
            Assert.Equal(SerialDispenserOrigin.Overridden, (await manager.GetAsync("custom-wo"))!.Origin);

            // Deleting tenant override reverts to global layer
            Assert.Equal(SerialDeleteOutcome.RevertedToInherited, await manager.DeleteAsync("custom-wo"));
            Assert.Equal(SerialDispenserOrigin.Inherited, (await manager.GetAsync("custom-wo"))!.Origin);
        }

        // Deleting global with no lower tier -> Deleted; second time -> NotFound
        Assert.Equal(SerialDeleteOutcome.Deleted, await manager.DeleteAsync("custom-wo"));
        Assert.Equal(SerialDeleteOutcome.NotFound, await manager.DeleteAsync("custom-wo"));
    }

    private sealed class TrackingNonEfCounterRepository : ISequenceCounterRepository
    {
        private long _value;
        public long CurrentValue => _value;

        public Task<long?> TryNextAsync(SequenceCounterKey key, long? maxValue = null, CancellationToken ct = default)
        {
            if (maxValue.HasValue && _value >= maxValue.Value)
            {
                return Task.FromResult<long?>(null);
            }

            _value++;
            return Task.FromResult<long?>(_value);
        }
    }

    private sealed class MachineValueSource : IListableContextValueSource
    {
        private static readonly SerialValueOption[] Options =
        [
            new("m-01", "M01", "CNC 01"),
            new("m-02", "M02", "CNC 02"),
        ];

        public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
        {
            var id = context.GetRequiredInput<string>();
            return Task.FromResult(new SerialValue(id, id.ToUpperInvariant()));
        }

        public Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
            => Task.FromResult(new SerialValueListResult(
                Options.Skip(query.Skip).Take(query.Take).ToArray(),
                Options.Length));
    }
}

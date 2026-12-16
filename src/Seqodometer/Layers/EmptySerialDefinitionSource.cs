namespace Seqodometer;

internal sealed class EmptySerialDefinitionSource : ISerialDefinitionSource
{
    public static EmptySerialDefinitionSource Instance { get; } = new();

    private EmptySerialDefinitionSource() { }

    public Task<SerialDefinition?> FindAsync(string name, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<SerialDefinition?>(null);
    }

    public Task<IReadOnlyList<SerialDefinition>> GetListAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<SerialDefinition>>([]);
    }
}

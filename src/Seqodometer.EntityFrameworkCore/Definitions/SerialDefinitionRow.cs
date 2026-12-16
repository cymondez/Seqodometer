namespace Seqodometer;

internal sealed class SerialDefinitionRow
{
    public long Id { get; set; }
    public string ScopeKey { get; set; } = string.Empty;
    public string? Scope { get; set; }
    public string Name { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

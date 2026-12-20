namespace Seqodometer;

internal sealed class SequenceCounterRow
{
    public long Id { get; set; }
    public string ScopeKey { get; set; } = string.Empty;
    public string PeriodKey { get; set; } = string.Empty;
    public string? Scope { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Period { get; set; }
    public long Value { get; set; }
}

namespace Seqodometer;

internal static class DistributedLockGuard
{
    public static void ValidateConfiguration(IDistributedLock distributedLock, SeqodometerLockingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate(distributedLock);
    }

    public static string CounterLockKey(SeqodometerLockingOptions options, SequenceCounterKey key)
        => $"{NormalizePrefix(options.KeyPrefix)}cnt:{EncodeScope(key.Scope)}:{key.Name.Length}:{key.Name}:{EncodePeriod(key.Period)}";

    public static string DefinitionLockKey(SeqodometerLockingOptions options, string definitionName, string? scope)
        => $"{NormalizePrefix(options.KeyPrefix)}def:{EncodeScope(scope)}:{definitionName.Length}:{definitionName}";

    private static string EncodeScope(string? scope)
        => scope is null ? "g" : $"s:{scope.Length}:{scope}";

    private static string EncodePeriod(string? period)
        => period is null ? "n" : $"p:{period}";

    public static async Task<IDistributedLockHandle> AcquireOrThrowAsync(
        IDistributedLock distributedLock,
        string resourceKey,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var handle = await distributedLock.TryAcquireAsync(resourceKey, timeout, ct);
        return handle ?? throw new TimeoutException(
            $"Timed out after {timeout} while waiting for distributed lock '{resourceKey}'.");
    }

    private static string NormalizePrefix(string? prefix)
        => string.IsNullOrEmpty(prefix) ? string.Empty : prefix;
}

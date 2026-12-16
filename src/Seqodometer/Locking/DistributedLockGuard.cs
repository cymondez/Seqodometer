namespace Seqodometer;

internal static class DistributedLockGuard
{
    public static void ValidateConfiguration(IDistributedLock distributedLock, SeqodometerLockingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate(distributedLock);
    }

    public static string CounterLockKey(SeqodometerLockingOptions options, SequenceCounterKey key)
        => $"{NormalizePrefix(options.KeyPrefix)}cnt:{key.Scope ?? "_"}:{key.Name}:{key.Period ?? "_"}";

    public static string DefinitionLockKey(SeqodometerLockingOptions options, string definitionName, string? scope)
        => $"{NormalizePrefix(options.KeyPrefix)}def:{scope ?? "_"}:{definitionName}";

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

using System.Security.Cryptography;
using System.Text;

namespace Seqodometer;

/// <summary>宣告式靜態樣板流水號預設實作。</summary>
public sealed class SequenceCodeGenerator : ISequenceCodeGenerator
{
    private readonly SeqodometerSequenceOptions _sequenceOptions;
    private readonly ISequenceCounterRepository _counterRepository;
    private readonly ISerialClock _clock;
    private readonly ISerialScopeAccessor _scopeAccessor;
    private readonly IDistributedLock _distributedLock;
    private readonly SeqodometerLockingOptions _lockingOptions;

    /// <summary>建立 <see cref="SequenceCodeGenerator"/> 實例。</summary>
    public SequenceCodeGenerator(
        SeqodometerSequenceOptions sequenceOptions,
        ISequenceCounterRepository counterRepository,
        ISerialClock clock,
        ISerialScopeAccessor scopeAccessor,
        IDistributedLock distributedLock,
        SeqodometerLockingOptions lockingOptions)
    {
        _sequenceOptions = sequenceOptions ?? throw new ArgumentNullException(nameof(sequenceOptions));
        _counterRepository = counterRepository ?? throw new ArgumentNullException(nameof(counterRepository));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _scopeAccessor = scopeAccessor ?? throw new ArgumentNullException(nameof(scopeAccessor));
        _distributedLock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
        _lockingOptions = lockingOptions ?? throw new ArgumentNullException(nameof(lockingOptions));
    }

    /// <inheritdoc />
    public async Task<string> NextAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!_sequenceOptions.TryGetTemplate(name, out var template))
        {
            throw new SequenceNotFoundException(name);
        }

        var now = await _clock.GetNowAsync(ct).ConfigureAwait(false);
        var period = template.PeriodOf(now);
        var scope = _scopeAccessor.CurrentScope;
        var counterName = BuildCounterName(name);
        var key = new SequenceCounterKey(counterName, period, scope);

        long? ordinal;
        if (_counterRepository.IsNativelyAtomic)
        {
            ordinal = await _counterRepository.TryNextAsync(key, template.MaxValue, ct).ConfigureAwait(false);
        }
        else
        {
            var lockKey = DistributedLockGuard.CounterLockKey(_lockingOptions, key);
            await using var handle = await DistributedLockGuard.AcquireOrThrowAsync(
                _distributedLock, lockKey, _lockingOptions.AcquireTimeout, ct).ConfigureAwait(false);
            ordinal = await _counterRepository.TryNextAsync(key, template.MaxValue, ct).ConfigureAwait(false);
        }

        if (ordinal is null)
        {
            throw new SequenceOverflowException(name, period);
        }

        return template.Render(now, ordinal.Value);
    }

    internal static string BuildCounterName(string name)
    {
        var raw = $"seq:{name}";
        if (raw.Length <= SequenceNumberLimits.NameLength)
        {
            return raw;
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 8));
        var maxPrefix = SequenceNumberLimits.NameLength - 4 - hash.Length - 1;
        return $"seq:{name[..maxPrefix]}:{hash}";
    }
}

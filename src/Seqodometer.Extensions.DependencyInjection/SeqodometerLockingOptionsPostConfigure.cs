using Microsoft.Extensions.Options;

namespace Seqodometer;

/// <summary>
/// 驗證 <see cref="SeqodometerLockingOptions"/> 與實際啟用之 <see cref="IDistributedLock"/>：
/// 當 <see cref="SeqodometerLockingOptions.RequireDistributedLock"/> 為 <c>true</c> 而鎖實作仍為單機 <see cref="LocalDistributedLock"/> 時快速失敗。
/// </summary>
public sealed class SeqodometerLockingOptionsPostConfigure : IValidateOptions<SeqodometerLockingOptions>
{
    private readonly IDistributedLock _distributedLock;

    /// <summary>建立啟動期分散式鎖定檢核器實例。</summary>
    public SeqodometerLockingOptionsPostConfigure(IDistributedLock distributedLock)
    {
        _distributedLock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
    }

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SeqodometerLockingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        try
        {
            options.Validate(_distributedLock);
            return ValidateOptionsResult.Success;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            return ValidateOptionsResult.Fail(ex.Message);
        }
    }
}

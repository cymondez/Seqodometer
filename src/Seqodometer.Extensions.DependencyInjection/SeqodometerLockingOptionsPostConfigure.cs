using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Seqodometer;

/// <summary>
/// 驗證 <see cref="SeqodometerLockingOptions"/> 與實際啟用之 <see cref="IDistributedLock"/>：
/// 當 <see cref="SeqodometerLockingOptions.RequireDistributedLock"/> 為 <c>true</c> 而鎖實作仍為單機 <see cref="LocalDistributedLock"/> 時快速失敗，
/// 並透過 <see cref="IServiceScopeFactory"/> 安全相容於 <c>Scoped</c> 生命週期的分散式鎖。
/// </summary>
public sealed class SeqodometerLockingOptionsPostConfigure : IValidateOptions<SeqodometerLockingOptions>
{
    private readonly IServiceScopeFactory _scopeFactory;

    /// <summary>建立啟動期分散式鎖定檢核器實例。</summary>
    public SeqodometerLockingOptionsPostConfigure(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    }

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SeqodometerLockingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        using var scope = _scopeFactory.CreateScope();
        var distributedLock = scope.ServiceProvider.GetRequiredService<IDistributedLock>();

        try
        {
            options.Validate(distributedLock);
            return ValidateOptionsResult.Success;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            return ValidateOptionsResult.Fail(ex.Message);
        }
    }
}

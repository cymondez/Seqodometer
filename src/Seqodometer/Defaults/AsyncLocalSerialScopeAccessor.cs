namespace Seqodometer;

/// <summary>以 <see cref="AsyncLocal{T}"/> 維護目前非同步控制流隔離範疇的預設存取器。</summary>
public sealed class AsyncLocalSerialScopeAccessor : ISerialScopeAccessor
{
    private readonly AsyncLocal<string?> _currentScope = new();

    /// <inheritdoc />
    public string? CurrentScope => _currentScope.Value;

    /// <summary>暫時切換目前控制流中的隔離範疇，於釋放時自動回復先前的範疇值。</summary>
    /// <param name="scope">目標隔離範疇識別碼（<c>null</c> 表示切換至全域層）。</param>
    /// <returns>釋放後回復先前範疇的控制權杖。</returns>
    public IDisposable BeginScope(string? scope)
    {
        var previous = _currentScope.Value;
        _currentScope.Value = scope;
        return new ScopeHandle(this, previous);
    }

    private sealed class ScopeHandle(AsyncLocalSerialScopeAccessor owner, string? previous) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner._currentScope.Value = previous;
            }
        }
    }
}

namespace Seqodometer;

/// <summary>提供當前操作所屬的隔離範疇識別（例如租戶、組織或站點代碼）；未設定時回傳 <c>null</c>。</summary>
public interface ISerialScopeAccessor
{
    /// <summary>取得當前隔離範疇代碼；全域／未指定範疇時為 <c>null</c>。</summary>
    string? CurrentScope { get; }
}

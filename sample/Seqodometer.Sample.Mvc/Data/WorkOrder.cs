using System.ComponentModel.DataAnnotations;

namespace Seqodometer.Sample.Mvc.Data;

/// <summary>示範業務單據實體：展示於同一資料庫交易內取得正式編號並落盤。</summary>
public sealed class WorkOrder
{
    public int Id { get; set; }

    [Required]
    [MaxLength(128)]
    public string OrderNo { get; set; } = string.Empty;

    [Required]
    [MaxLength(64)]
    public string DispenserName { get; set; } = string.Empty;

    [MaxLength(64)]
    public string PlantKey { get; set; } = string.Empty;

    [MaxLength(64)]
    public string MachineKey { get; set; } = string.Empty;

    [MaxLength(256)]
    public string Description { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

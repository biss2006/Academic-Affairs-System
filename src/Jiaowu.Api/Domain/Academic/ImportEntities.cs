using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class DataImportBatch : EntityBase
{
    public required string Module { get; set; }
    public required string Target { get; set; }
    public required string FileName { get; set; }
    public long FileSize { get; set; }
    public required string FileSha256 { get; set; }
    public Guid CreatedByUserId { get; set; }
    public Guid? CollegeId { get; set; }
    public DataImportBatchStatus Status { get; set; }
    public int TotalRows { get; set; }
    public int CreatedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int ErrorCount { get; set; }
    public string? ErrorJson { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public enum DataImportBatchStatus
{
    PreviewSucceeded = 1,
    Succeeded = 2,
    Failed = 3
}

using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

// One policy per approval type. Extensions are a comma-separated allowlist.
public sealed class ApprovalAttachmentPolicy : EntityBase
{
    public required string ApprovalType { get; set; }
    public required string AllowedExtensions { get; set; }
    public long MaxFileBytes { get; set; }
    public int MaxFileCount { get; set; }
}

public sealed class ApprovalAttachment : EntityBase
{
    public required string ApprovalType { get; set; }
    public Guid ApprovalId { get; set; }
    public Guid UploadedByUserId { get; set; }
    public required string FileName { get; set; }
    public required string StorageProvider { get; set; }
    public required string StorageKey { get; set; }
    public long Length { get; set; }
}

public sealed class ApprovalAttachmentStorageSetting : EntityBase
{
    public required string Provider { get; set; }
}

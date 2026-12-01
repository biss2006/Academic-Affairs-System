using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

// A separate row for every decision, including later reviews after resubmission.
public sealed class ApprovalReviewEvent : EntityBase
{
    [MaxLength(40)] public required string Type { get; set; }
    public Guid ApprovalId { get; set; }
    public Guid? SecondaryId { get; set; }
    public Guid ReviewerUserId { get; set; }
    public DateTime ReviewedAt { get; set; }
    public bool Approved { get; set; }
    [MaxLength(40)] public string? Stage { get; set; }
    public string? Comment { get; set; }
}

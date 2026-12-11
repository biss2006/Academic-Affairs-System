using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class ThesisFinalSubmission : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public int Version { get; set; }
    public string? StudentNote { get; set; }
    public ThesisArchiveStatus Status { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public bool? AdvisorApproved { get; set; }
    public string? AdvisorNote { get; set; }
    public Guid? AdvisorReviewedByUserId { get; set; }
    public DateTime? AdvisorReviewedAt { get; set; }
}

public enum ThesisArchiveStatus
{
    Pending,
    Returned,
    Locked,
    AdvisorPending
}

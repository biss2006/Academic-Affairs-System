using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public enum ThesisProcessKind { TaskBook, Guidance, Midterm, Extension, AssignmentChange }
public enum ThesisProcessStatus { Pending, AwaitingCollege, Approved, Returned, Withdrawn }

public sealed class ThesisProcessRecord : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public ThesisProcessKind Kind { get; set; }
    public ThesisProcessStatus Status { get; set; }
    public bool IsSuperseded { get; set; }
    public required string Content { get; set; }
    public required string AssignmentTitle { get; set; }
    public Guid AssignmentAdvisorId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string? ProposedTitle { get; set; }
    public Guid? ProposedAdvisorId { get; set; }
    public bool ExtendProposal { get; set; }
    public DateOnly? RequestedDeadline { get; set; }
    public string? AdvisorNote { get; set; }
    public Guid? AdvisorReviewedByUserId { get; set; }
    public DateTime? AdvisorReviewedAt { get; set; }
    public string? CollegeNote { get; set; }
    public Guid? CollegeReviewedByUserId { get; set; }
    public DateTime? CollegeReviewedAt { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}

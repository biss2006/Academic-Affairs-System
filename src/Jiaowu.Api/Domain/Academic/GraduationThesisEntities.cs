using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class GraduationThesisBatch : EntityBase
{
    public required string Name { get; set; }
    public int GraduationYear { get; set; }
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public Guid CollegeId { get; set; }
    public College? College { get; set; }
    public DateOnly ProposalDeadline { get; set; }
    public DateOnly? ManuscriptDeadline { get; set; }
    public bool IsOpen { get; set; }
    public bool SelectionEnabled { get; set; }
    public bool ProcessManagementEnabled { get; set; }
    public bool QualityManagementEnabled { get; set; }
    public int AdvisorWeight { get; set; }
    public int ReviewerWeight { get; set; }
    public int DefenseWeight { get; set; }
    public DateOnly? SelectionDeadline { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public ICollection<GraduationThesisProject> Projects { get; set; } = [];
}

public sealed class GraduationThesisProject : EntityBase
{
    public Guid BatchId { get; set; }
    public GraduationThesisBatch? Batch { get; set; }
    public int GraduationYear { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public string? Title { get; set; }
    public Guid? AdvisorId { get; set; }
    public DateOnly? ProposalDeadlineOverride { get; set; }
    public DateOnly? ManuscriptDeadlineOverride { get; set; }
    public Teacher? Advisor { get; set; }
    public ThesisProposalStatus ProposalStatus { get; set; }
    public ThesisProgress Progress { get; set; }
    public DateTime? ResultPublishedAt { get; set; }
    public Guid? ResultPublishedByUserId { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public ICollection<ThesisProposalSubmission> Submissions { get; set; } = [];
    public Guid? EligibleManuscriptId { get; set; }
    public string? EligibilityNote { get; set; }
    public Guid? EligibilityReviewedByUserId { get; set; }
    public DateTime? EligibilityReviewedAt { get; set; }
    public ICollection<ThesisManuscript> Manuscripts { get; set; } = [];
    public ICollection<ThesisDefenseRound> DefenseRounds { get; set; } = [];
}

public sealed class ThesisProposalSubmission : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public int Version { get; set; }
    public required string Title { get; set; }
    public Guid AdvisorId { get; set; }
    public string? Note { get; set; }
    public ThesisProposalStatus Status { get; set; } = ThesisProposalStatus.Pending;
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}

public sealed class ThesisAssignmentChange : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public string? PreviousTitle { get; set; }
    public Guid? PreviousAdvisorId { get; set; }
    public required string Title { get; set; }
    public Guid AdvisorId { get; set; }
    public Guid ChangedByUserId { get; set; }
    public string? Reason { get; set; }
}

public enum ThesisProposalStatus
{
    NotSubmitted,
    Pending,
    Returned,
    Approved
}

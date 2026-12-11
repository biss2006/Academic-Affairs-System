using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public enum ThesisProgress
{
    AwaitingManuscript,
    AdvisorReview,
    AdvisorReturned,
    AwaitingReviewer,
    ReviewerReview,
    ReviewerReturned,
    ReadyForDefense,
    DefenseScheduled,
    RevisionRequired,
    RevisionReview,
    RedefenseRequired,
    ReadyToPublish,
    Published
}

public enum ThesisDefenseDecision
{
    Passed = 1,
    Revise,
    Redefend,
    Failed
}

public sealed class ThesisManuscript : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public int Version { get; set; }
    public bool IsDefenseRevision { get; set; }
    public string? StudentNote { get; set; }
    public Guid? AdvisorReviewedByUserId { get; set; }
    public DateTime? AdvisorReviewedAt { get; set; }
    public bool? AdvisorApproved { get; set; }
    public string? AdvisorNote { get; set; }
    public decimal? AdvisorScore { get; set; }
    public Guid? ReviewerId { get; set; }
    public Teacher? Reviewer { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public bool? AdmittedToDefense { get; set; }
    public string? ReviewerNote { get; set; }
    public decimal? ReviewerScore { get; set; }
}

public sealed class ThesisDefensePanel : EntityBase
{
    public Guid BatchId { get; set; }
    public GraduationThesisBatch? Batch { get; set; }
    public required string Name { get; set; }
    public DateTime StartsAt { get; set; }
    public required string Location { get; set; }
    public Guid ChairId { get; set; }
    public Teacher? Chair { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public ICollection<ThesisDefensePanelMember> Members { get; set; } = [];
    public ICollection<ThesisDefenseRound> Rounds { get; set; } = [];
}

public sealed class ThesisDefensePanelMember
{
    public Guid PanelId { get; set; }
    public ThesisDefensePanel? Panel { get; set; }
    public Guid TeacherId { get; set; }
    public Teacher? Teacher { get; set; }
}

public sealed class ThesisDefenseRound : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public Guid PanelId { get; set; }
    public ThesisDefensePanel? Panel { get; set; }
    public Guid ManuscriptId { get; set; }
    public int Round { get; set; }
    public ThesisDefenseDecision? Decision { get; set; }
    public decimal? Score { get; set; }
    public decimal? AdvisorScore { get; set; }
    public decimal? ReviewerScore { get; set; }
    public decimal? DefenseScore { get; set; }
    public int AdvisorWeight { get; set; }
    public int ReviewerWeight { get; set; }
    public int DefenseWeight { get; set; }
    public string? Note { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }
}

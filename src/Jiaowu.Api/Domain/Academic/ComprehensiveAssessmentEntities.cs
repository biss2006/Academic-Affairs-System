using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Domain.Academic;

public sealed class ComprehensiveAssessmentScheme : EntityBase
{
    public required string Name { get; set; }
    public int Version { get; set; } = 1;
    public Guid? CollegeId { get; set; }
    public College? College { get; set; }
    public ComprehensiveAssessmentSchemeStatus Status { get; set; } =
        ComprehensiveAssessmentSchemeStatus.Draft;
    public ComprehensiveAssessmentRankingScope RankingScope { get; set; } =
        ComprehensiveAssessmentRankingScope.AdministrativeClass;
    public int PublicityDays { get; set; } = 7;
    public string? Notes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public ApplicationUser? CreatedByUser { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<ComprehensiveAssessmentDimension> Dimensions { get; set; } = [];
    public ICollection<ComprehensiveAssessmentRule> Rules { get; set; } = [];
}

public sealed class ComprehensiveAssessmentDimension : EntityBase
{
    public Guid ComprehensiveAssessmentSchemeId { get; set; }
    public ComprehensiveAssessmentScheme? Scheme { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public ComprehensiveAssessmentSourceType SourceType { get; set; }
    public decimal Weight { get; set; }
    public decimal MaxScore { get; set; } = 100;
    public int SortOrder { get; set; }
    public bool IsRequired { get; set; } = true;
    public string? SettingsJson { get; set; }
}

public sealed class ComprehensiveAssessmentRule : EntityBase
{
    public Guid ComprehensiveAssessmentSchemeId { get; set; }
    public ComprehensiveAssessmentScheme? Scheme { get; set; }
    public Guid ComprehensiveAssessmentDimensionId { get; set; }
    public ComprehensiveAssessmentDimension? Dimension { get; set; }
    public required string Category { get; set; }
    public required string Level { get; set; }
    public decimal Score { get; set; }
    public decimal? CategoryCap { get; set; }
    public int SortOrder { get; set; }
}

public sealed class ComprehensiveAssessmentBatch : EntityBase
{
    public Guid ComprehensiveAssessmentSchemeId { get; set; }
    public ComprehensiveAssessmentScheme? Scheme { get; set; }
    public required string Name { get; set; }
    public required string AcademicYear { get; set; }
    public Guid? AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public Guid? CollegeId { get; set; }
    public College? College { get; set; }
    public ComprehensiveAssessmentBatchStatus Status { get; set; } =
        ComprehensiveAssessmentBatchStatus.Draft;
    public ComprehensiveAssessmentCalculationStatus CalculationStatus { get; set; } =
        ComprehensiveAssessmentCalculationStatus.NotStarted;
    public string? CalculationError { get; set; }
    public DateTime? CalculatedAt { get; set; }
    public DateTime? PublicityStartsAt { get; set; }
    public DateTime? PublicityEndsAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public int PublicationCount { get; set; }
    public string? Notes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public ApplicationUser? CreatedByUser { get; set; }
    public ICollection<ComprehensiveAssessmentDeclaration> Declarations { get; set; } = [];
    public ICollection<ComprehensiveAssessmentResult> Results { get; set; } = [];
    public ICollection<ComprehensiveAssessmentPublication> Publications { get; set; } = [];
}

public sealed class ComprehensiveAssessmentDeclaration : EntityBase
{
    public Guid ComprehensiveAssessmentBatchId { get; set; }
    public ComprehensiveAssessmentBatch? Batch { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid ComprehensiveAssessmentDimensionId { get; set; }
    public ComprehensiveAssessmentDimension? Dimension { get; set; }
    public Guid? ComprehensiveAssessmentRuleId { get; set; }
    public ComprehensiveAssessmentRule? Rule { get; set; }
    public required string Title { get; set; }
    public required string Category { get; set; }
    public required string Level { get; set; }
    public DateOnly OccurredOn { get; set; }
    public string? EvidenceDescription { get; set; }
    public string? EvidenceUrl { get; set; }
    public decimal ClaimedScore { get; set; }
    public decimal? ApprovedScore { get; set; }
    public ComprehensiveAssessmentDeclarationStatus Status { get; set; } =
        ComprehensiveAssessmentDeclarationStatus.Draft;
    public DateTime? SubmittedAt { get; set; }
    public Guid? CounselorReviewedByUserId { get; set; }
    public DateTime? CounselorReviewedAt { get; set; }
    public string? CounselorComment { get; set; }
    public Guid? CollegeReviewedByUserId { get; set; }
    public DateTime? CollegeReviewedAt { get; set; }
    public string? CollegeComment { get; set; }
}

public sealed class ComprehensiveAssessmentResult : EntityBase
{
    public Guid ComprehensiveAssessmentBatchId { get; set; }
    public ComprehensiveAssessmentBatch? Batch { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public decimal TotalScore { get; set; }
    public int? ClassRank { get; set; }
    public int? MajorRank { get; set; }
    public int? CollegeRank { get; set; }
    public int MissingRequiredDimensionCount { get; set; }
    public DateTime CalculatedAt { get; set; }
    public ICollection<ComprehensiveAssessmentResultDetail> Details { get; set; } = [];
}

public sealed class ComprehensiveAssessmentResultDetail : EntityBase
{
    public Guid ComprehensiveAssessmentResultId { get; set; }
    public ComprehensiveAssessmentResult? Result { get; set; }
    public Guid ComprehensiveAssessmentDimensionId { get; set; }
    public ComprehensiveAssessmentDimension? Dimension { get; set; }
    public ComprehensiveAssessmentSourceStatus SourceStatus { get; set; }
    public decimal? RawScore { get; set; }
    public decimal WeightedScore { get; set; }
    public string? Explanation { get; set; }
    public string? SourceSnapshotJson { get; set; }
}

public sealed class ComprehensiveAssessmentAppeal : EntityBase
{
    public Guid ComprehensiveAssessmentBatchId { get; set; }
    public ComprehensiveAssessmentBatch? Batch { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid? ComprehensiveAssessmentResultDetailId { get; set; }
    public ComprehensiveAssessmentResultDetail? ResultDetail { get; set; }
    public required string Reason { get; set; }
    public ComprehensiveAssessmentAppealStatus Status { get; set; } =
        ComprehensiveAssessmentAppealStatus.Submitted;
    public string? ReviewComment { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public sealed class ComprehensiveAssessmentPublication : EntityBase
{
    public Guid ComprehensiveAssessmentBatchId { get; set; }
    public ComprehensiveAssessmentBatch? Batch { get; set; }
    public int Version { get; set; }
    public ComprehensiveAssessmentPublicationType Type { get; set; }
    public Guid PublishedByUserId { get; set; }
    public ApplicationUser? PublishedByUser { get; set; }
    public DateTime PublishedAt { get; set; }
    public string? Note { get; set; }
}

public enum ComprehensiveAssessmentSchemeStatus { Draft = 1, Published = 2, Archived = 3 }
public enum ComprehensiveAssessmentRankingScope { AdministrativeClass = 1, Major = 2, College = 3 }
public enum ComprehensiveAssessmentSourceType
{
    Academic = 1,
    PhysicalFitness = 2,
    DormitoryHygiene = 3,
    Attendance = 4,
    Declaration = 5
}
public enum ComprehensiveAssessmentBatchStatus
{
    Draft = 1,
    Collecting = 2,
    Reviewing = 3,
    Publicizing = 4,
    Published = 5
}
public enum ComprehensiveAssessmentCalculationStatus
{
    NotStarted = 0,
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4
}
public enum ComprehensiveAssessmentDeclarationStatus
{
    Draft = 1,
    Submitted = 2,
    CounselorApproved = 3,
    Approved = 4,
    Rejected = 5,
    Withdrawn = 6
}
public enum ComprehensiveAssessmentSourceStatus { Available = 1, Missing = 2, Exempt = 3 }
public enum ComprehensiveAssessmentAppealStatus { Submitted = 1, Approved = 2, Rejected = 3 }
public enum ComprehensiveAssessmentPublicationType { Publicity = 1, Final = 2, Revision = 3 }

using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;

public sealed record ComprehensiveAssessmentSchemeRequest(
    [Required, MaxLength(150)] string Name, int Version, Guid? CollegeId,
    ComprehensiveAssessmentRankingScope RankingScope, int PublicityDays,
    [MaxLength(1000)] string? Notes,
    [Required] IReadOnlyList<ComprehensiveAssessmentDimensionRequest> Dimensions,
    [Required] IReadOnlyList<ComprehensiveAssessmentRuleRequest> Rules);
public sealed record ComprehensiveAssessmentDimensionRequest(
    [Required, MaxLength(50)] string Code, [Required, MaxLength(100)] string Name,
    ComprehensiveAssessmentSourceType SourceType, decimal Weight, decimal MaxScore,
    int SortOrder, bool IsRequired, string? SettingsJson);
public sealed record ComprehensiveAssessmentRuleRequest(
    [Required] string DimensionCode, [Required, MaxLength(100)] string Category,
    [Required, MaxLength(100)] string Level, decimal Score, decimal? CategoryCap, int SortOrder);
public sealed record ComprehensiveAssessmentBatchRequest(
    Guid SchemeId, [Required, MaxLength(150)] string Name, [Required, MaxLength(20)] string AcademicYear,
    Guid? AcademicTermId, Guid? CollegeId, [MaxLength(1000)] string? Notes,
    bool LiveEstimationEnabled = true,
    IReadOnlyList<ComprehensiveAssessmentScheduleNodeRequest>? ScheduleNodes = null,
    IReadOnlyList<ComprehensiveAssessmentDimensionLockPlanRequest>? DimensionLocks = null);
public sealed record ComprehensiveAssessmentScheduleNodeRequest(
    ComprehensiveAssessmentScheduleNodeType NodeType, DateTimeOffset ScheduledAt,
    ComprehensiveAssessmentScheduleExecutionMode ExecutionMode = ComprehensiveAssessmentScheduleExecutionMode.Manual,
    [MaxLength(500)] string? Note = null);
public sealed record ComprehensiveAssessmentDimensionLockPlanRequest(Guid DimensionId, DateTimeOffset? PlannedLockAt);
public sealed record ComprehensiveAssessmentScheduleRequest(
    [Required] IReadOnlyList<ComprehensiveAssessmentScheduleNodeRequest> Nodes,
    [Required] IReadOnlyList<ComprehensiveAssessmentDimensionLockPlanRequest> DimensionLocks);
public sealed record LockAssessmentDimensionRequest(DateTimeOffset? DataCutoffAt = null);
public sealed record UnlockAssessmentDimensionRequest([Required, MaxLength(500)] string Reason);
public sealed record ChangeAssessmentBatchStatusRequest(ComprehensiveAssessmentBatchStatus Status);
public sealed record PublicationRequest([MaxLength(500)] string? Note, bool Force = false);
public sealed record ComprehensiveAssessmentDeclarationRequest(
    Guid BatchId, Guid RuleId, [Required, MaxLength(200)] string Title, DateOnly OccurredOn,
    [MaxLength(1000)] string? EvidenceDescription, [MaxLength(500)] string? EvidenceUrl);
public sealed record ReviewAssessmentDeclarationRequest(bool Approved, decimal? ApprovedScore, [MaxLength(500)] string? Comment);
public sealed record ComprehensiveAssessmentAppealRequest(Guid BatchId, Guid? ResultDetailId, [Required, MaxLength(1000)] string Reason);
public sealed record ReviewAssessmentAppealRequest(bool Approved, [Required, MaxLength(500)] string Comment);

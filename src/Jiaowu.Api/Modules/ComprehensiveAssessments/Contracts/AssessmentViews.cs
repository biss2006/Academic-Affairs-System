using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;

public sealed record AssessmentDeclarationView(
    Guid Id, Guid ComprehensiveAssessmentBatchId, string BatchName, Guid StudentId,
    string StudentNumber, string Name, string ClassName, Guid ComprehensiveAssessmentDimensionId,
    string DimensionName, decimal DimensionMaxScore, Guid? ComprehensiveAssessmentRuleId, string Title, string Category,
    string Level, DateOnly OccurredOn, string? EvidenceDescription, string? EvidenceUrl,
    decimal ClaimedScore, decimal? ApprovedScore, ComprehensiveAssessmentDeclarationStatus Status,
    DateTime? SubmittedAt, string? CounselorComment, string? CollegeComment, DateTime CreatedAt);
public sealed record ComprehensiveAssessmentLiveResultView(
    Guid Id, Guid StudentId, string StudentNumber, string Name, string ClassName,
    string MajorName, string CollegeName, decimal EstimatedTotalScore,
    int MissingRequiredDimensionCount, DateTime CalculatedAt,
    IReadOnlyList<ComprehensiveAssessmentLiveResultDetailView> Details);
public sealed record ComprehensiveAssessmentLiveResultDetailView(
    Guid Id, Guid ComprehensiveAssessmentDimensionId, string Name,
    ComprehensiveAssessmentSourceType SourceType, decimal Weight,
    ComprehensiveAssessmentSourceStatus SourceStatus, decimal? RawScore,
    decimal WeightedScore, bool IsLocked, int? LockVersion, string? Explanation);

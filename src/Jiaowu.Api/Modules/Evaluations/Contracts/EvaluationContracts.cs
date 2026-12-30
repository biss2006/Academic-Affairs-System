using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Evaluations.Contracts;

public sealed record EvaluationSetupRequest(
    Guid AcademicTermId,
    [MaxLength(120)] string Name,
    DateTime? StartsAt,
    DateTime? EndsAt,
    IReadOnlyCollection<EvaluationDimensionRequest> Dimensions);

public sealed record EvaluationDimensionRequest(
    [MaxLength(60)] string Name,
    int MaxScore);

public sealed record SubmitEvaluationRequest(
    Guid SetupId,
    IReadOnlyCollection<EvaluationScoreRequest> Scores);

public sealed record EvaluationScoreRequest(
    Guid DimensionId,
    int Score);

public sealed record TeacherEvaluationTaskResult(
    Guid SetupId,
    string SetupName,
    TeacherEvaluationTask Task,
    int StudentCount,
    double AverageTotal,
    IReadOnlyCollection<TeacherEvaluationDimensionResult> Dimensions);

public sealed record TeacherEvaluationTask(
    Guid Id,
    string TaskNumber,
    string Name,
    Guid AcademicTermId,
    string CourseCode,
    string CourseName);

public sealed record TeacherEvaluationDimensionResult(
    Guid DimensionId,
    string DimensionName,
    int MaxScore,
    double AverageScore,
    decimal TotalScore,
    int Count);

public sealed record TeachingObservationRequest(
    Guid TeachingTaskId,
    EvaluationSource Source,
    int Score,
    [MaxLength(1000)] string Strengths,
    [MaxLength(1000)] string Issues,
    [MaxLength(1000)] string Recommendation);

public sealed record TeachingImprovementPlanRequest(
    Guid TeachingTaskId,
    [MaxLength(1000)] string ProblemSummary,
    [MaxLength(2000)] string Actions,
    DateOnly? DueDate);

public sealed record TeachingImprovementReviewRequest(bool IsApproved, [MaxLength(1000)] string Comment);

public sealed record ClosurePlanSummary(
    Guid Id, Guid AcademicTermId, string TermName, DateOnly TermStartDate,
    Guid TeachingTaskId, string TaskNumber, string CourseName, string TeacherName,
    string ProblemSummary, string Actions, DateOnly? DueDate, string Status,
    string? LatestReviewComment, bool HasReview);

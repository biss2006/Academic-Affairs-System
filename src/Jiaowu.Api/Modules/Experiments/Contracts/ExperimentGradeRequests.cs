using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Experiments.Contracts;

public sealed record ExperimentGradeSheetRequest(
    Guid ExperimentProjectId,
    [Range(typeof(decimal), "0.1", "100")] decimal ContributionWeight,
    [Range(typeof(decimal), "0", "100")] decimal PassScore,
    IReadOnlyCollection<ExperimentGradeItemRequest> Items);

public sealed record ExperimentGradeSettingsRequest(
    [Range(typeof(decimal), "0.1", "100")] decimal ContributionWeight,
    [Range(typeof(decimal), "0", "100")] decimal PassScore,
    IReadOnlyCollection<ExperimentGradeItemRequest> Items);

public sealed record ExperimentGradeItemRequest(
    [Required, MaxLength(60)] string Name,
    ExperimentGradeItemKind Kind,
    [Range(typeof(decimal), "0.1", "100")] decimal Weight);

public sealed record ExperimentGradeRecordsRequest(
    IReadOnlyCollection<ExperimentGradeRecordRequest> Records);

public sealed record ExperimentGradeRecordRequest(
    Guid Id,
    ExperimentParticipationStatus ParticipationStatus,
    bool SafetyViolation,
    [Range(1, 20)] int AttemptNumber,
    [MaxLength(500)] string? SubmissionReference,
    DateTime? SubmittedAt,
    bool IsLate,
    [MaxLength(500)] string? TeacherComment,
    IReadOnlyCollection<ExperimentGradeItemScoreRequest> ItemScores);

public sealed record ExperimentGradeItemScoreRequest(
    Guid ExperimentGradeItemId,
    decimal? Score,
    [MaxLength(300)] string? Comment);

public sealed record ExperimentGradeReviewRequest(
    [MaxLength(500)] string? Comment);

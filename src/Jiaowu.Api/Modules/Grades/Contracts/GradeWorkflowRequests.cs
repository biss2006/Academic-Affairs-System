using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Grades.Contracts;

public sealed record GradePartialSubmitRequest(
    IReadOnlyCollection<Guid> RecordIds,
    bool RegularScore,
    bool FinalScore,
    IReadOnlyCollection<Guid>? GradeItemIds,
    bool FinalEvaluation = false);

public sealed record GradeRecordBatchRequest(
    [MinLength(1)] IReadOnlyCollection<Guid> RecordIds);

public sealed record GradeEvaluationToolRequest(
    [Range(typeof(decimal), "0", "100")] decimal PassScore = 60,
    [Range(typeof(decimal), "0", "100")] decimal AMinimum = 90,
    [Range(typeof(decimal), "0", "100")] decimal BMinimum = 80,
    [Range(typeof(decimal), "0", "100")] decimal CMinimum = 70,
    [Range(typeof(decimal), "0", "100")] decimal DMinimum = 60);

public sealed record ImportExperimentScoresRequest(Guid GradeItemId);

public sealed record GradeReviewRequest(
    [MaxLength(500)] string? Comment);

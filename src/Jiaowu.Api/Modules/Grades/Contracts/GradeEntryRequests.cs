using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Grades.Contracts;

public sealed record GradeSheetRequest(
    Guid TeachingTaskId,
    [Range(typeof(decimal), "0", "100")] decimal RegularWeight,
    [Range(typeof(decimal), "0", "100")] decimal FinalWeight,
    IReadOnlyCollection<GradeItemRequest>? Items);

public sealed record GradeItemRequest(
    [MaxLength(60)] string Name,
    [Range(typeof(decimal), "0", "100")] decimal Weight);

public sealed record GradeWeightsRequest(
    [Range(typeof(decimal), "0", "100")] decimal RegularWeight,
    [Range(typeof(decimal), "0", "100")] decimal FinalWeight,
    IReadOnlyCollection<GradeItemRequest>? Items);

public sealed record GradeRecordsRequest(
    IReadOnlyCollection<GradeRecordRequest> Records);

public sealed record GradeRecordRequest(
    Guid Id,
    decimal? RegularScore,
    decimal? FinalScore,
    IReadOnlyCollection<GradeItemScoreRequest>? ItemScores,
    GradeExamStatus ExamStatus,
    [MaxLength(300)] string? Notes,
    GradeResult? Result = null);

public sealed record GradeItemScoreRequest(
    Guid GradeItemId,
    decimal? Score);

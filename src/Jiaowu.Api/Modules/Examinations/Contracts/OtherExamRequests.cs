using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Examinations.Contracts;

public sealed record CreateOtherExamRequest([Required, MaxLength(60)] string ExamCode, [Required, MaxLength(150)] string Name, DateOnly ExamDate, OtherExamMetricKind MetricKind, decimal? MaxScore, [MaxLength(500)] string? LevelOptions, [MaxLength(150)] string? Organizer);
public sealed record ReplaceOtherExamResultsRequest(List<OtherExamResultRequest> Results);
public sealed record OtherExamResultRequest([Required] string StudentNumber, decimal? Score, string? Level, bool? IsPassed, string? Notes);
public sealed record OtherExamBatchCursor(DateOnly ExamDate, DateTime CreatedAt, Guid Id);
public sealed record OtherExamResultCursor(string StudentNumber, Guid Id);

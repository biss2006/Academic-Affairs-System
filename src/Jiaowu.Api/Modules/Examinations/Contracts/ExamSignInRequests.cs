using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Examinations.Contracts;

public sealed record ExamSignInExportRequest(
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    Guid? BuildingId = null,
    Guid? ClassroomId = null,
    [MaxLength(100)] string? Keyword = null);

public sealed record ExamScheduleResponse(
    Guid Id,
    string PlanName,
    DateOnly ExamDate,
    int StartPeriod,
    int PeriodCount,
    DateTime StartsAt,
    DateTime EndsAt,
    string TaskNumber,
    string CourseCode,
    string CourseName,
    string? ClassroomName,
    string? BuildingName,
    IReadOnlyCollection<string> InvigilatorNames,
    string? SeatNumber,
    int? StudentCount,
    bool IsExam);

using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Timetables;

public enum TimetableResourceType
{
    Class = 1,
    Teacher = 2,
    Classroom = 3
}

public sealed record TimetableData(
    TimetableTermDto Term,
    TimetableSubjectDto Subject,
    TimetableSubjectDto? Class,
    TimetableStudentDto? Student,
    TimetablePlanDto? Plan,
    IReadOnlyList<TimetableSlotDto> Slots,
    IReadOnlyList<TimetableEntryDto> Entries,
    IReadOnlyList<FlexibleCourseDto> FlexibleCourses,
    IReadOnlyList<TimetableEntryDto> ExamEntries)
{
    public IReadOnlyList<TimetableEntryDto> ExperimentEntries { get; init; } = [];
}

public sealed record TimetableTermDto(
    Guid Id,
    string Name,
    string AcademicYear,
    TermSeason Season,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsCurrent);

public sealed record TimetableSubjectDto(
    Guid Id,
    string Code,
    string Name,
    TimetableResourceType Type,
    int? Grade,
    Guid? MajorId,
    string? MajorName,
    Guid? CollegeId,
    string? CollegeName,
    Guid? CampusId,
    Guid? BuildingId,
    string? Description);

public sealed record TimetableStudentDto(string StudentNumber, string Name);

public sealed record TimetablePlanDto(
    Guid Id,
    string Name,
    string Version,
    SchedulePlanStatus Status,
    DateTime? PublishedAt,
    DateTime UpdatedAt);

public sealed record TimetableSlotDto(
    int PeriodNumber,
    string Name,
    TimeOnly StartsAt,
    TimeOnly EndsAt);

public sealed record TimetableEntryDto(
    Guid Id,
    Guid TeachingTaskId,
    string TaskNumber,
    string TaskName,
    string CourseCode,
    string CourseName,
    IEnumerable<string> TeacherNames,
    IEnumerable<string> ClassNames,
    string ClassroomName,
    string? BuildingName,
    string? CampusName,
    int DayOfWeek,
    int StartPeriod,
    int PeriodCount,
    int StartWeek,
    int EndWeek,
    WeekPattern WeekPattern,
    string? Notes,
    bool IsExam = false,
    string? ExamPlanName = null,
    DateOnly? ExamDate = null,
    DateTime UpdatedAt = default,
    bool IsExperiment = false,
    Guid? ExperimentProjectId = null,
    string? ExperimentProjectCode = null,
    string? ExperimentProjectName = null,
    DateOnly? ExperimentDate = null,
    ExperimentArrangementMode? ExperimentArrangementMode = null,
    ScheduleEntryKind Kind = ScheduleEntryKind.Lecture,
    int ExamRoomCount = 1);

public sealed record FlexibleCourseDto(
    Guid Id,
    string TaskNumber,
    string Name,
    string CourseCode,
    string CourseName,
    decimal Credits,
    int TotalHours,
    int StartWeek,
    int EndWeek,
    int WeeklyHours,
    IEnumerable<string> TeacherNames,
    IEnumerable<string> ClassNames,
    string? Notes,
    DateTime UpdatedAt = default);

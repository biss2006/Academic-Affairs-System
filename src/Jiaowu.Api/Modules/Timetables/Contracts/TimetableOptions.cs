using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Timetables.Contracts;

public sealed record PersonalCalendarSubscriptionResponse(
    bool IsEnabled,
    string? FeedUrl,
    string? FeedPath,
    string? WebcalUrl,
    DateTime? CreatedAt);

public sealed record TimetableOptionsResponse(
    IReadOnlyList<TimetableTermOption> Terms,
    IReadOnlyList<TimetableCollegeOption> Colleges,
    IReadOnlyList<TimetableMajorOption> Majors,
    IReadOnlyList<TimetableClassOption> Classes);

public sealed record TimetableTermOption(
    Guid Id,
    string Name,
    string AcademicYear,
    TermSeason Season,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsCurrent,
    bool IsArchived,
    bool HasPublishedTimetable);

public sealed record TimetableCollegeOption(Guid Id, string Code, string Name);

public sealed record TimetableMajorOption(
    Guid Id,
    string Code,
    string Name,
    Guid CollegeId);

public sealed record TimetableClassOption(
    Guid Id,
    string Code,
    string Name,
    int Grade,
    Guid MajorId,
    string MajorName,
    Guid CollegeId,
    string CollegeName,
    bool HasPublishedTimetable);

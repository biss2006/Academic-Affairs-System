using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.CourseSelection.Contracts;

internal sealed record StudentSelectionOptions(
    SelectionRoundInfo Round, SelectionStudentInfo Student, IReadOnlyList<StudentOfferingDto> Offerings,
    IReadOnlyList<OtherRoundClass> OtherRoundClasses);

internal sealed record OtherRoundClass(Guid CourseId, string CourseName, string TaskNumber,
    IReadOnlyList<StudentScheduleDto> Schedules);

internal sealed record SelectionRoundInfo(
    Guid Id, string Name, DateTime StartsAt, DateTime EndsAt, DateTime WithdrawalEndsAt,
    decimal MaxCredits, int? MaxCourseCount, CourseSelectionScope Scope,
    int[] EligibleGrades, CourseSelectionRoundStatus Status, bool IsAvailableNow);

internal sealed record SelectionStudentInfo(Guid Id, string StudentNumber, string Name, string ClassName, int Grade);

internal sealed record StudentEnrollmentInfo(
    Guid Id, Guid CourseSelectionOfferingId, Guid RoundId, string RoundName, string TermName,
    Guid TeachingTaskId, string TaskNumber, string CourseCode, string CourseName, decimal Credits,
    IEnumerable<string> TeacherNames, CourseEnrollmentStatus Status, EnrollmentType EnrollmentType,
    DateTime EnrolledAt, DateTime? WaitlistedAt, DateTime? WaitlistResolvedAt,
    string? WaitlistResolutionReason, DateTime? WithdrawnAt, bool CanWithdraw);

public sealed record StudentOfferingDto(
    Guid Id,
    Guid TeachingTaskId,
    Guid CourseId,
    string TaskNumber,
    string CourseCode,
    string CourseName,
    decimal Credits,
    IEnumerable<string> TeacherNames,
    int Capacity,
    int EnrolledCount,
    int WaitlistedCount,
    bool IsOpenToAll,
    CourseEnrollmentStatus? EnrollmentStatus,
    bool IsFlexible,
    bool IsRetake,
    IEnumerable<StudentScheduleDto> Schedules,
    int? WaitlistPosition);

public sealed record StudentScheduleDto(
    int DayOfWeek,
    int StartPeriod,
    int PeriodCount,
    int StartWeek,
    int EndWeek,
    WeekPattern WeekPattern,
    string ClassroomName);

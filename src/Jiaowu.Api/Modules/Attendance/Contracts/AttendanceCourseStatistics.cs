using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Attendance.Contracts;

public sealed record AttendanceCourseStatistics(
    AttendanceStatisticsCourse Course,
    AttendanceStatisticsSummary Summary,
    IReadOnlyList<AttendanceStatusStatistics> StatusDistribution,
    IReadOnlyList<AttendanceSessionStatistics> Sessions,
    IReadOnlyList<AttendanceStudentStatistics> Students);

public sealed record AttendanceStatisticsCourse(
    Guid Id,
    string TaskNumber,
    string TaskName,
    string CourseCode,
    string CourseName,
    string TermName);

public sealed record AttendanceStatisticsSummary(
    int StudentCount,
    int SubmittedSheetCount,
    int RecordCount,
    int RequiredCount,
    decimal? OverallAttendanceRate,
    int PerfectAttendanceCount,
    int AbnormalStudentCount);

public sealed record AttendanceStatusStatistics(
    AttendanceStatus Status,
    string Label,
    int Count);

public sealed record AttendanceSessionStatistics(
    Guid Id,
    string Name,
    DateTime AttendanceDate,
    int TotalCount,
    int RequiredCount,
    int PresentCount,
    int AbsentCount,
    int LateCount,
    int LeaveCount,
    int ExcusedCount,
    decimal? AttendanceRate);

public sealed record AttendanceStudentStatistics(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string ClassName,
    int TotalCount,
    int RequiredCount,
    int PresentCount,
    int AbsentCount,
    int LateCount,
    int LeaveCount,
    int ExcusedCount,
    decimal? AttendanceRate);

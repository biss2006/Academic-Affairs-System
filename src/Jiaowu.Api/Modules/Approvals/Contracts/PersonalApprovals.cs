using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Approvals.Contracts;

public sealed record StudentCourseApplicationRecord(
    Guid Id, ApprovalStatus Status, string Reason, string? ReviewComment, DateTime SubmittedAt, string CourseName);

public sealed record GradeChangeOption(
    Guid Id, string StudentName, string StudentNumber, string CourseName, decimal? TotalScore);

public sealed record StudentApprovalCourseOption(
    Guid TeachingTaskId,
    Guid CourseId,
    string TaskNumber,
    string CourseCode,
    string CourseName,
    decimal Credits,
    string AcademicTermName,
    IEnumerable<string> TeacherNames,
    bool HasPublishedSchedule,
    TeachingTaskSchedulingMode SchedulingMode);

public sealed record StudentApprovalGradeOption(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    decimal Credits,
    decimal? TotalScore,
    decimal? GradePoint,
    GradeExamStatus ExamStatus,
    string AcademicTermName,
    string TaskNumber,
    DateTime? PublishedAt);

public sealed record StudentCourseSubstitutionRecord(
    Guid Id,
    ApprovalStatus Status,
    string Reason,
    string? ReviewComment,
    DateTime SubmittedAt,
    string OriginalCourseCode,
    string OriginalCourseName,
    string SubstituteCourseCode,
    string SubstituteCourseName);

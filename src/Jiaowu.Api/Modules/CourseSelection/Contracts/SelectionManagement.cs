using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.CourseSelection.Contracts;

public sealed record CourseSelectionRoundRequest(
    Guid AcademicTermId,
    [Required, MaxLength(120)] string Name,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime WithdrawalEndsAt,
    [Range(typeof(decimal), "0.5", "99")] decimal MaxCredits,
    [Range(1, 100)] int? MaxCourseCount,
    IReadOnlyCollection<int>? EligibleGrades,
    [MaxLength(500)] string? Notes,
    CourseSelectionScope Scope = CourseSelectionScope.All);

public sealed record CourseSelectionOfferingRequest(
    Guid TeachingTaskId,
    [Range(1, 10000)] int Capacity,
    bool IsOpenToAll,
    [MaxLength(500)] string? Notes);

public sealed record StudentEnrollmentRequest(Guid OfferingId);

public sealed record AdminEnrollmentRequest(
    [MinLength(1)] IReadOnlyCollection<Guid> StudentIds);

public sealed record ForceEnrollmentRequest(
    [MinLength(1)] IReadOnlyCollection<Guid> StudentIds);

public sealed record CourseEnrollmentQuery(
    Guid? AcademicTermId,
    Guid? CourseId,
    Guid? CollegeId,
    Guid? MajorId,
    Guid? AdministrativeClassId,
    int? Grade,
    int? EnrollmentYear,
    CourseEnrollmentStatus? Status,
    EnrollmentType? EnrollmentType,
    ApprovalStatus? ExemptionStatus,
    string? Keyword,
    int Page = 1,
    int PageSize = 20);

public sealed record CourseEnrollmentListItem(
    Guid Id,
    Guid StudentId,
    Guid CourseSelectionOfferingId,
    string TermName,
    DateOnly TermStartDate,
    string CollegeName,
    string CourseCode,
    string CourseName,
    string TaskNumber,
    decimal Credits,
    string StudentNumber,
    string StudentName,
    string MajorName,
    string ClassName,
    int Grade,
    CourseEnrollmentStatus Status,
    EnrollmentType EnrollmentType,
    DateTime? EnrolledAt,
    DateTime? WithdrawnAt,
    ApprovalStatus? ExemptionStatus);

public sealed record EnrollmentStudentIdentity(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string MajorName,
    string ClassName,
    int Grade);

public sealed record StudentEnrollmentSummary(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string MajorName,
    string ClassName,
    int Grade,
    IReadOnlyList<CourseEnrollmentListItem> Courses,
    int CourseCount,
    decimal ActiveCredits);

using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Contracts;

public sealed record StudentStatusChangePage(
    IReadOnlyCollection<StudentStatusChangeListItem> Items,
    int Total,
    int Page,
    int PageSize,
    int ActionableTotal,
    int FinishedTotal);

public sealed record StudentStatusChangeListItem(
    Guid Id,
    Guid StudentId,
    string StudentNumber,
    string Name,
    string ClassName,
    string CollegeName,
    StudentStatusChangeType Type,
    StudentStatus OriginalStatus,
    StudentStatus TargetStatus,
    string Reason,
    StudentStatusChangeState State,
    string? ReviewComment,
    DateTime SubmittedAt,
    DateTime? ReviewedAt,
    DateTime? ApprovedAt,
    Guid? SubmittedByUserId,
    string? SubmittedByName,
    Guid? StudentUserId,
    Guid? AffectedTermId,
    string? AffectedTermName,
    string? OriginalClassName,
    string? TargetClassName,
    DateOnly? ServiceStartDate,
    DateOnly? DischargeDate,
    Guid OriginalCollegeId,
    Guid? TargetCollegeId,
    Guid? ReceivingCollegeId,
    Guid? ReceivingCollegeReviewerId,
    DateTime? ReceivingCollegeReviewedAt,
    string? ReceivingCollegeReviewComment);

public sealed record StudentStatusChangeRequest(
    StudentStatusChangeType Type,
    [Required, MinLength(10), MaxLength(1000)] string Reason,
    Guid? AffectedTermId = null,
    Guid? TargetClassId = null,
    DateOnly? ServiceStartDate = null,
    DateOnly? DischargeDate = null);

public sealed record CourseImpactItem(Guid TeachingTaskId, string TaskName, string TermName, string Disposition, CourseImpactGrade? Grade = null, int FutureExperimentBookings = 0);
public sealed record CourseImpactGrade(decimal? RegularScore, decimal? FinalScore, decimal? TotalScore, decimal? GradePoint,
    string? Result, bool? IsPassed, string ExamStatus, string? Notes, decimal RegularWeight, decimal FinalWeight,
    string EvaluationMethod, IReadOnlyCollection<CourseImpactItemScore> Items);
public sealed record CourseImpactItemScore(Guid GradeItemId, string Name, decimal Weight, decimal? Score);

public sealed record StudentStatusReviewRequest(
    bool Approved,
    [MaxLength(500)] string? Comment,
    bool AcknowledgeDraftGradeArchive = false);

public sealed record StudentStatusCorrectionRequest(
    StudentStatus ExpectedStatus, Guid ExpectedClassId, StudentStatus TargetStatus, Guid TargetClassId,
    [Required, MinLength(10), MaxLength(1000)] string Reason);

public sealed record StudentDischargeReportRequest(DateOnly DischargeDate, [MaxLength(500)] string? Notes);
public sealed record StudentExperimentCancellationRequest([Required, MinLength(10), MaxLength(500)] string Reason);

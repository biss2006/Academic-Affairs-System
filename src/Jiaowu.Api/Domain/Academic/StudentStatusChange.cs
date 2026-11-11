using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class StudentStatusChange : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public StudentStatusChangeType Type { get; set; }
    public StudentStatus OriginalStatus { get; set; }
    public StudentStatus TargetStatus { get; set; }
    public required string Reason { get; set; }
    public StudentStatusChangeState State { get; set; } =
        StudentStatusChangeState.Submitted;
    public string? ReviewComment { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public Guid? SubmittedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? AffectedTermId { get; set; }
    public AcademicTerm? AffectedTerm { get; set; }
    public Guid? OriginalClassId { get; set; }
    public AdministrativeClass? OriginalClass { get; set; }
    public Guid? TargetClassId { get; set; }
    public AdministrativeClass? TargetClass { get; set; }
    public DateOnly? ServiceStartDate { get; set; }
    public DateOnly? DischargeDate { get; set; }
    public Guid? ReceivingCollegeId { get; set; }
    public Guid? ReceivingCollegeReviewerId { get; set; }
    public DateTime? ReceivingCollegeReviewedAt { get; set; }
    [global::System.ComponentModel.DataAnnotations.MaxLength(500)]
    public string? ReceivingCollegeReviewComment { get; set; }
}

// A durable exclusion prevents a class assignment from reintroducing a course
// after the student resumes study. It is also the audit trail for the removal.
public sealed class StudentStatusChangeCourseEffect : EntityBase
{
    public Guid StudentStatusChangeId { get; set; }
    public StudentStatusChange? StudentStatusChange { get; set; }
    public Guid StudentId { get; set; }
    public Guid TeachingTaskId { get; set; }
}

// Immutable snapshot of an editable, unpublished grade row removed when an
// authorized reviewer confirms its handling as part of a status change.
public sealed class StudentStatusChangeGradeArchive : EntityBase
{
    public Guid StudentStatusChangeId { get; set; }
    public StudentStatusChange? StudentStatusChange { get; set; }
    public Guid StudentId { get; set; }
    public Guid TeachingTaskId { get; set; }
    public Guid GradeSheetId { get; set; }
    public Guid OriginalGradeRecordId { get; set; }
    public Guid ArchivedByUserId { get; set; }
    public DateTime ArchivedAt { get; set; }
    public required string SnapshotJson { get; set; }
}

// Reports are append-only: correcting a reported date creates another record.
// They do not by themselves approve resumption or change student status.
public sealed class StudentMilitaryDischargeReport : EntityBase
{
    public Guid StudentId { get; set; }
    public Guid EnlistmentChangeId { get; set; }
    public StudentStatusChange? EnlistmentChange { get; set; }
    public DateOnly DischargeDate { get; set; }
    public Guid ReportedByUserId { get; set; }
    public DateTime ReportedAt { get; set; }
    [global::System.ComponentModel.DataAnnotations.MaxLength(500)]
    public string? Notes { get; set; }
}

public sealed class StudentStatusChangeExperimentEffect : EntityBase
{
    public Guid StudentStatusChangeId { get; set; }
    public StudentStatusChange? StudentStatusChange { get; set; }
    public Guid ExperimentBookingId { get; set; }
    public Guid ExperimentSessionId { get; set; }
    public Guid StudentId { get; set; }
    public DateTime CancelledAt { get; set; }
    public Guid? CancelledByUserId { get; set; }
    [global::System.ComponentModel.DataAnnotations.MaxLength(500)]
    public string? Reason { get; set; }
}

public sealed class StudentStatusChangeEvent : EntityBase
{
    public Guid StudentStatusChangeId { get; set; }
    public StudentStatusChange? StudentStatusChange { get; set; }
    public StudentStatusChangeState FromState { get; set; }
    public StudentStatusChangeState ToState { get; set; }
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAt { get; set; }
    public string? Comment { get; set; }
}

public enum StudentStatusChangeType
{
    Suspension = 1,
    Resumption = 2,
    Withdrawal = 3,
    Enlistment = 4,
    Demotion = 5,
    ClassTransfer = 6,
    MajorTransfer = 7,
    DataCorrection = 8
}

public enum StudentStatusChangeState
{
    Submitted = 1,
    CounselorApproved = 2,
    CollegeApproved = 3,
    Approved = 4,
    Rejected = 5,
    Cancelled = 6
}

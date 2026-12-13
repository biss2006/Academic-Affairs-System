using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class StudentIdentityChange : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public required string ChangesJson { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Submitted;
    public string? PendingSlot { get; set; } = "pending";
    public string? ReviewComment { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public sealed class StudentLeave : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public StudentLeaveType Type { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public required string Reason { get; set; }
    public StudentLeaveStatus Status { get; set; } = StudentLeaveStatus.Submitted;
    public string? ReviewComment { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public enum StudentLeaveType { Sick = 1, Personal = 2, Official = 3, Bereavement = 4, Other = 5 }
public enum StudentLeaveStatus { Submitted = 1, Approved = 2, Rejected = 3, Withdrawn = 4 }

public interface ICourseApproval
{
    Guid Id { get; }
    Guid StudentId { get; }
    string? ReviewerRoleSnapshot { get; }
    ApprovalStatus Status { get; set; }
    string? ReviewComment { get; set; }
    DateTime? ReviewedAt { get; set; }
    Guid? ReviewedByUserId { get; set; }
}

// ═══════════════ 免修 ═══════════════
public sealed class CourseExemption : EntityBase, ICourseApproval
{
    public string? ReviewerRoleSnapshot { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public required string Reason { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Submitted;
    public string? ReviewComment { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
}

// ═══════════════ 缓考 ═══════════════
public sealed class DeferredExam : EntityBase, ICourseApproval
{
    public string? ReviewerRoleSnapshot { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public required string Reason { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Submitted;
    public string? ReviewComment { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
}

// ═══════════════ 成绩修改（三级审批） ═══════════════
public sealed class GradeModification : EntityBase
{
    public Guid GradeRecordId { get; set; }
    public GradeRecord? GradeRecord { get; set; }
    public decimal CurrentScore { get; set; }
    public decimal RequestedScore { get; set; }
    public GradeResult? CurrentResult { get; set; }
    public GradeResult? RequestedResult { get; set; }
    public required string Reason { get; set; }
    public GradeModificationStatus Status { get; set; } = GradeModificationStatus.TeacherSubmitted;
    public string? ReviewComment { get; set; }
    public Guid ApplicantUserId { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CollegeReviewedAt { get; set; }
    public Guid? CollegeReviewedByUserId { get; set; }
    public DateTime? FinalReviewedAt { get; set; }
    public Guid? FinalReviewedByUserId { get; set; }
    public GradeAppeal? GradeAppeal { get; set; }
}

// ═══════════════ 成绩异议（学生发起，教师答复后可转成绩修改） ═══════════════
public sealed class GradeAppeal : EntityBase
{
    public Guid GradeRecordId { get; set; }
    public GradeRecord? GradeRecord { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public required string Reason { get; set; }
    public GradeAppealStatus Status { get; set; } = GradeAppealStatus.Submitted;
    public string? TeacherResponse { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public Guid? GradeModificationId { get; set; }
    public GradeModification? GradeModification { get; set; }
}

// ═══════════════ 课程替代 ═══════════════
public sealed class CourseSubstitution : EntityBase, ICourseApproval
{
    public string? ReviewerRoleSnapshot { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid OriginalCourseId { get; set; }
    public Course? OriginalCourse { get; set; }
    public Guid SubstituteCourseId { get; set; }
    public Course? SubstituteCourse { get; set; }
    // The published rule that authorized this exception.  Keeping it on the
    // application makes later curriculum and audit results explainable even
    // when course metadata changes.
    public Guid? CourseEquivalencyRuleId { get; set; }
    public CourseEquivalencyRule? CourseEquivalencyRule { get; set; }
    public required string Reason { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Submitted;
    public string? ReviewComment { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
}

// Applies only to new requests. Existing requests retain their role snapshot.
public sealed class ApprovalRouteSetting : EntityBase
{
    public required string Type { get; set; }
    public required string ReviewerRole { get; set; }
}

// A formal, reusable replacement relationship.  Applications may only use an
// enabled rule; approval remains a student-specific decision.
public sealed class CourseEquivalencyRule : EntityBase
{
    public Guid OriginalCourseId { get; set; }
    public Course? OriginalCourse { get; set; }
    public Guid SubstituteCourseId { get; set; }
    public Course? SubstituteCourse { get; set; }
    public Guid? MajorId { get; set; }
    public Major? Major { get; set; }
    public int? EffectiveGrade { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? Notes { get; set; }
}

public enum ApprovalStatus
{
    Submitted = 1,
    Approved = 2,
    Rejected = 3
}

public enum GradeModificationStatus
{
    TeacherSubmitted = 1,
    CollegeApproved = 2,
    Approved = 3,
    Rejected = 4
}

public enum GradeAppealStatus
{
    Submitted = 1,
    Withdrawn = 2,
    Rejected = 3,
    ModificationPending = 4,
    Resolved = 5,
    ModificationRejected = 6
}

using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

// ═══════════════ 免修 ═══════════════
public sealed class CourseExemption : EntityBase
{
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
public sealed class DeferredExam : EntityBase
{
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
    public required string Reason { get; set; }
    public GradeModificationStatus Status { get; set; } = GradeModificationStatus.TeacherSubmitted;
    public string? ReviewComment { get; set; }
    public Guid ApplicantUserId { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CollegeReviewedAt { get; set; }
    public Guid? CollegeReviewedByUserId { get; set; }
    public DateTime? FinalReviewedAt { get; set; }
    public Guid? FinalReviewedByUserId { get; set; }
}

// ═══════════════ 课程替代 ═══════════════
public sealed class CourseSubstitution : EntityBase
{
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

using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class TeachingIssueNote : EntityBase
{
    public Guid TeachingTaskId { get; set; }
    public required string Kind { get; set; }
    public Guid OperatorId { get; set; }
    public required string Content { get; set; }
}

public sealed class TeachingMonitoringSetting : EntityBase
{
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public DateTime GradeDeadline { get; set; }
    public DateTime ExperimentGradeDeadline { get; set; }
    public int ReminderCooldownHours { get; set; } = 24;
}

public sealed class TeachingMonitoringReminder : EntityBase
{
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public TeachingMonitoringReminderKind Kind { get; set; }
    public Guid SentByUserId { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public required string Message { get; set; }
}

public enum TeachingMonitoringReminderKind
{
    All = 1,
    CourseGrade = 2,
    ExperimentGrade = 3
}

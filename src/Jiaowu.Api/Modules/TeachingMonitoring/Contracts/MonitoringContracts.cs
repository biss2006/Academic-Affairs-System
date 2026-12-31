using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Contracts;

public sealed record TeachingMonitoringSettingRequest(
    DateTime GradeDeadline,
    DateTime ExperimentGradeDeadline,
    int ReminderCooldownHours);

public sealed record TeachingMonitoringSettingDto(
    Guid AcademicTermId,
    DateTime GradeDeadline,
    DateTime ExperimentGradeDeadline,
    int ReminderCooldownHours,
    bool IsCustomized);

public sealed record TeachingMonitoringReminderRequest(
    TeachingMonitoringReminderKind Kind,
    [System.ComponentModel.DataAnnotations.MaxLength(500)] string? Message);

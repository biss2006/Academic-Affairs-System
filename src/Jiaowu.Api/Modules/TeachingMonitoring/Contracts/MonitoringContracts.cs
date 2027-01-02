using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Contracts;

public sealed record IssueNoteRequest(Guid RequestId, string Kind, string Content);
public sealed record TeachingIssueRow(Guid TaskId, string TaskNumber, string CourseName, string CollegeName,
    string Kind, bool Urgent, int Students, int? RoomCapacity, int Capacity, int Waiting, DateTime? LastFollowUp);
public sealed record TeachingIssuePage(int Total, IReadOnlyDictionary<string, int> Counts, TeachingIssueRow[] Items);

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

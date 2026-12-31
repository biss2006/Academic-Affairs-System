using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Domain.Academic;

public sealed class WarningRule : EntityBase
{
    public WarningType Type { get; set; }
    public required string Name { get; set; }
    public decimal Threshold { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool NotifyStudent { get; set; } = true;
    public bool NotifyCounselor { get; set; } = true;
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public string? Description { get; set; }
    // Auto-check schedule (per-type, independent)
    public bool AutoCheckEnabled { get; set; }
    public int? CheckDayOfWeek { get; set; } // null = daily
    public int CheckHour { get; set; } = 8;
    public int CheckMinute { get; set; }
    public DateTime? LastCheckAt { get; set; }
}

public sealed class WarningRecord : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public WarningType Type { get; set; }
    public WarningStatus Status { get; set; } = WarningStatus.Active;
    public decimal TriggerValue { get; set; }
    public required string Detail { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public string? AcknowledgeComment { get; set; }
    public Guid AcademicTermId { get; set; }
    public AcademicRiskCase? RiskCase { get; set; }
}

/// <summary>Confidential follow-up work created for an academic warning.</summary>
public sealed class AcademicRiskCase : EntityBase
{
    public Guid WarningRecordId { get; set; }
    public WarningRecord? WarningRecord { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid AssignedCounselorUserId { get; set; }
    public ApplicationUser? AssignedCounselorUser { get; set; }
    public AcademicRiskCaseStatus Status { get; set; } = AcademicRiskCaseStatus.PendingFollowUp;
    public DateOnly FollowUpDueDate { get; set; }
    public DateOnly? ReviewDate { get; set; }
    public DateTime? TaskCompletedAt { get; set; }
    public List<AcademicRiskCaseEntry> Entries { get; set; } = [];
}

/// <summary>The student, assigned counselor and authorized academic managers can read the full entry and recorder name.</summary>
public sealed class AcademicRiskCaseEntry : EntityBase
{
    public Guid AcademicRiskCaseId { get; set; }
    public AcademicRiskCase? AcademicRiskCase { get; set; }
    public AcademicRiskEntryType Type { get; set; }
    public required string Content { get; set; }
    public DateTime OccurredAt { get; set; }
    public Guid RecordedByUserId { get; set; }
    public ApplicationUser? RecordedByUser { get; set; }
}

public enum WarningType
{
    FailedCredits = 1,
    LowGPA = 2,
    Absenteeism = 3,
    GraduationDelay = 4
}

public enum WarningStatus
{
    Active = 1,
    Acknowledged = 2,
    Resolved = 3,
    Dismissed = 4
}

public enum AcademicRiskCaseStatus { PendingFollowUp = 1, InProgress = 2, PendingReview = 3, Closed = 4 }
public enum AcademicRiskEntryType { Counseling = 1, SupportMeasure = 2, Review = 3 }

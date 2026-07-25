using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class AttendanceSheet : EntityBase
{
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public required string Name { get; set; }
    public DateTime AttendanceDate { get; set; }
    public AttendanceSheetStatus Status { get; set; } = AttendanceSheetStatus.Draft;
    public string? Notes { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public ICollection<AttendanceRecord> Records { get; set; } = [];
}

public sealed class AttendanceRecord
{
    public Guid AttendanceSheetId { get; set; }
    public AttendanceSheet? AttendanceSheet { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
    public string? Notes { get; set; }
}

public enum AttendanceSheetStatus
{
    Draft = 1,
    Submitted = 2
}

public enum AttendanceStatus
{
    Present = 1,
    Absent = 2,
    Late = 3,
    Leave = 4,
    Excused = 5
}

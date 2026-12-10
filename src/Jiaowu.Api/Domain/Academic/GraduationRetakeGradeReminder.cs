namespace Jiaowu.Api.Domain.Academic;

public sealed class GraduationRetakeGradeReminder
{
    public Guid GraduationAuditBatchId { get; set; }
    public GraduationAuditBatch? GraduationAuditBatch { get; set; }
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public DateTime SendAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int NotificationCount { get; set; }
}

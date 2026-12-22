using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class DegreeAwardBatch : EntityBase
{
    public required string Name { get; set; }
    public int GraduationYear { get; set; }
    public int EnrollmentYear { get; set; }
    public required string DegreeName { get; set; }
    public decimal MinimumGradePoint { get; set; } = 2.0m;
    public DegreeThesisRequirement ThesisRequirement { get; set; }
    public DegreeAwardBatchStatus Status { get; set; } = DegreeAwardBatchStatus.Draft;
    public string? Notes { get; set; }
    public DateTime? CalculatedAt { get; set; }
    public Guid? CalculationRequestedByUserId { get; set; }
    public AuditCalculationStatus CalculationStatus { get; set; }
    public string? CalculationError { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<DegreeAwardResult> Results { get; set; } = [];
}

public sealed class DegreeAwardResult : EntityBase
{
    public Guid DegreeAwardBatchId { get; set; }
    public DegreeAwardBatch? DegreeAwardBatch { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public GraduationAuditConclusion? GraduationConclusionSnapshot { get; set; }
    public string? ExceptionReasonEn { get; set; }
    public Guid? GraduationAuditResultId { get; set; }
    public GraduationAuditResult? GraduationAuditResult { get; set; }
    public decimal AverageGradePoint { get; set; }
    public Guid? ThesisProjectId { get; set; }
    public string? ThesisTitle { get; set; }
    public decimal? ThesisScore { get; set; }
    public DateTime? ThesisPublishedAt { get; set; }
    public DegreeThesisStatus ThesisStatus { get; set; }
    public DegreeAwardConclusion CalculatedConclusion { get; set; }
    public DegreeAwardConclusion Conclusion { get; set; }
    public required string ExceptionReason { get; set; }
    public bool IsOverridden { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public enum DegreeAwardBatchStatus
{
    Draft = 1,
    Published = 2
}

public enum AuditCalculationStatus
{
    NotCalculated = 0,
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4
}

public enum DegreeAwardConclusion
{
    NotGranted = 1,
    Granted = 2
}

public enum DegreeThesisRequirement { None, PublishedPassed, ArchivedPassed }
public enum DegreeThesisStatus { NotRequired, Missing, Unpublished, NotPassed, Passed, Archived }

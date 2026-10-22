using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Domain.Academic;

public sealed class DormitoryBuilding : EntityBase
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public Guid? CampusId { get; set; }
    public Campus? Campus { get; set; }
    public int FloorCount { get; set; }
    public DormitoryGenderPolicy GenderPolicy { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? Notes { get; set; }
    public ICollection<DormitoryRoom> Rooms { get; set; } = [];
}

public sealed class DormitoryRoom : EntityBase
{
    public Guid DormitoryBuildingId { get; set; }
    public DormitoryBuilding? DormitoryBuilding { get; set; }
    public required string RoomNumber { get; set; }
    public int Floor { get; set; }
    public DormitoryGenderPolicy GenderPolicy { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? Notes { get; set; }
    public ICollection<DormitoryBed> Beds { get; set; } = [];
    public ICollection<DormitoryHygieneScore> HygieneScores { get; set; } = [];
}

public sealed class DormitoryBed : EntityBase
{
    public Guid DormitoryRoomId { get; set; }
    public DormitoryRoom? DormitoryRoom { get; set; }
    public required string BedNumber { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DormitoryOccupancy? Occupancy { get; set; }
}

public sealed class DormitoryOccupancy : EntityBase
{
    public Guid DormitoryBedId { get; set; }
    public DormitoryBed? DormitoryBed { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public DateOnly CheckInDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
}

public sealed class DormitoryAllocationBatch : EntityBase
{
    public required string Name { get; set; }
    public DormitoryAllocationMode Mode { get; set; }
    public DormitoryAllocationBatchStatus Status { get; set; } = DormitoryAllocationBatchStatus.Committed;
    public int RequestedCount { get; set; }
    public int AssignedCount { get; set; }
    public Guid CreatedByUserId { get; set; }
    public ApplicationUser? CreatedByUser { get; set; }
    public string? RequestPayload { get; set; }
    public string? ResultPayload { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public sealed class DormitoryStayHistory : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid? FromBedId { get; set; }
    public DormitoryBed? FromBed { get; set; }
    public Guid? ToBedId { get; set; }
    public DormitoryBed? ToBed { get; set; }
    public DormitoryStayAction Action { get; set; }
    public string? Reason { get; set; }
    public Guid? DormitoryApplicationId { get; set; }
    public Guid? DormitoryAllocationBatchId { get; set; }
    public DormitoryAllocationBatch? DormitoryAllocationBatch { get; set; }
    public Guid OperatedByUserId { get; set; }
    public DateOnly? EffectiveDate { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public sealed class DormitoryApplication : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public DormitoryApplicationType Type { get; set; }
    public Guid? CurrentBedId { get; set; }
    public Guid? PreferredBuildingId { get; set; }
    public DormitoryBuilding? PreferredBuilding { get; set; }
    public Guid? PreferredRoomId { get; set; }
    public DormitoryRoom? PreferredRoom { get; set; }
    public required string Reason { get; set; }
    public DormitoryApplicationStatus Status { get; set; } = DormitoryApplicationStatus.Submitted;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public Guid? CounselorReviewedByUserId { get; set; }
    public DateTime? CounselorReviewedAt { get; set; }
    public string? CounselorComment { get; set; }
    public Guid? FinalReviewedByUserId { get; set; }
    public DateTime? FinalReviewedAt { get; set; }
    public string? FinalComment { get; set; }
    public Guid? TargetBedId { get; set; }
}

public sealed class DormitoryHygieneBatch : EntityBase
{
    public required string Name { get; set; }
    public DateOnly InspectionDate { get; set; }
    public string? Inspector { get; set; }
    public DormitoryHygieneBatchStatus Status { get; set; } = DormitoryHygieneBatchStatus.Draft;
    public int PublicationCount { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<DormitoryHygieneScore> Scores { get; set; } = [];
}

public sealed class DormitoryHygieneScore : EntityBase
{
    public Guid DormitoryHygieneBatchId { get; set; }
    public DormitoryHygieneBatch? DormitoryHygieneBatch { get; set; }
    public Guid DormitoryRoomId { get; set; }
    public DormitoryRoom? DormitoryRoom { get; set; }
    public decimal FloorScore { get; set; }
    public decimal BeddingScore { get; set; }
    public decimal BelongingsScore { get; set; }
    public decimal FacilitiesScore { get; set; }
    public decimal SafetyScore { get; set; }
    public decimal TotalScore { get; set; }
    public DormitoryHygieneGrade Grade { get; set; }
    public bool IsViolation { get; set; }
    public string? Issues { get; set; }
    public string? Notes { get; set; }
}

public sealed class DormitoryHygieneCalculation : EntityBase
{
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public DormitoryHygieneCalculationStatus Status { get; set; } = DormitoryHygieneCalculationStatus.Queued;
    public Guid CreatedByUserId { get; set; }
    public ApplicationUser? CreatedByUser { get; set; }
    public int SelectedBatchCount { get; set; }
    public int StudentCount { get; set; }
    public int StudentWithoutScoreCount { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public ICollection<DormitoryHygieneCalculationBatch> SelectedBatches { get; set; } = [];
    public ICollection<DormitoryHygieneStudentSummary> Results { get; set; } = [];
}

public sealed class DormitoryHygieneCalculationBatch : EntityBase
{
    public Guid DormitoryHygieneCalculationId { get; set; }
    public DormitoryHygieneCalculation? DormitoryHygieneCalculation { get; set; }
    public Guid DormitoryHygieneBatchId { get; set; }
    public DormitoryHygieneBatch? DormitoryHygieneBatch { get; set; }
}

public sealed class DormitoryHygieneStudentSummary : EntityBase
{
    public Guid DormitoryHygieneCalculationId { get; set; }
    public DormitoryHygieneCalculation? DormitoryHygieneCalculation { get; set; }
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public decimal? AverageScore { get; set; }
    public int ExpectedBatchCount { get; set; }
    public int IncludedScoreCount { get; set; }
    public int MissingScoreCount { get; set; }
    public int ViolationCount { get; set; }
}

public enum DormitoryGenderPolicy { Any = 0, Male = 1, Female = 2 }
public enum DormitoryAllocationMode { Manual = 1, Automatic = 2 }
public enum DormitoryAllocationBatchStatus { Queued = 1, Running = 2, PreviewReady = 3, Committed = 4, Failed = 5 }
public enum DormitoryStayAction { CheckIn = 1, Transfer = 2, Checkout = 3 }
public enum DormitoryApplicationType { Transfer = 1, Checkout = 2 }
public enum DormitoryApplicationStatus { Submitted = 1, CounselorApproved = 2, Approved = 3, Rejected = 4, Cancelled = 5 }
public enum DormitoryHygieneBatchStatus { Draft = 1, Published = 2 }
public enum DormitoryHygieneGrade { Excellent = 1, Good = 2, Qualified = 3, Unqualified = 4 }
public enum DormitoryHygieneCalculationStatus { Queued = 1, Running = 2, Succeeded = 3, Failed = 4 }

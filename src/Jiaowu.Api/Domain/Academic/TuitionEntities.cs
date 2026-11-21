using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class TuitionTermSetting : EntityBase
{
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public decimal CreditUnitPrice { get; set; }
    public TuitionTermStatus Status { get; set; } = TuitionTermStatus.Draft;
    public DateTime? CreditsLockedAt { get; set; }
    public Guid? CreditsLockedByUserId { get; set; }
}

public sealed class TuitionBill : EntityBase
{
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public decimal BaseTuition { get; set; }
    public decimal AccommodationFee { get; set; }
    public decimal CreditCount { get; set; }
    public decimal CreditFee { get; set; }
    public Guid? CurrentCreditSnapshotId { get; set; }
    public decimal ReconciliationAdjustment { get; set; }
    public decimal BasePaid { get; set; }
    public decimal AccommodationPaid { get; set; }
    public decimal CreditPaid { get; set; }
    public decimal AdjustmentPaid { get; set; }
    public ICollection<TuitionPayment> Payments { get; set; } = [];
}

public sealed class TuitionCreditSnapshot : EntityBase
{
    public Guid TuitionBillId { get; set; }
    public TuitionBill? TuitionBill { get; set; }
    public decimal CreditCount { get; set; }
    public decimal CreditFee { get; set; }
    public decimal CreditUnitPrice { get; set; }
    public Guid? CalculatedByUserId { get; set; }
    public DateTime CalculatedAt { get; set; }
    public required string CoursesJson { get; set; }
}

public sealed class TuitionPayment : EntityBase
{
    public Guid TuitionBillId { get; set; }
    public TuitionBill? TuitionBill { get; set; }
    public TuitionFeeItem Item { get; set; }
    public decimal Amount { get; set; }
    public TuitionPaymentMethod Method { get; set; }
    public string? ReferenceNumber { get; set; }
    public Guid ConfirmedByUserId { get; set; }
    public DateTime ConfirmedAt { get; set; }
}

public enum TuitionTermStatus { Draft = 1, CreditsLocked = 2, OpenForPayment = 3, Reconciliation = 4, Closed = 5 }
public enum TuitionFeeItem { BaseTuition = 1, CreditFee = 2, AccommodationFee = 3, ReconciliationAdjustment = 4 }
public enum TuitionPaymentMethod { Offline = 1, Balance = 2 }

public sealed class FeeCatalogItem : EntityBase
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public required string PresetAmountsJson { get; set; }
    public bool AllowCustomAmount { get; set; }
    public bool IsEnabled { get; set; } = true;
}

public sealed class FeeCatalogPayment : EntityBase
{
    public Guid FeeCatalogItemId { get; set; }
    public FeeCatalogItem? FeeCatalogItem { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid RequestId { get; set; }
    public required string ItemName { get; set; }
    public decimal Amount { get; set; }
}

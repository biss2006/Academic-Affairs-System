namespace Jiaowu.Api.Modules.CampusServices.Contracts;

public sealed record TuitionPriceRequest(decimal CreditUnitPrice);
public sealed record ReconcileRequest(decimal Amount, string? Reason);
public sealed record OfflineTuitionPaymentRequest(string? ReferenceNumber);

internal sealed record CreditSnapshotCourse(string CourseCode, string CourseName, decimal Credits, string[] Sources);

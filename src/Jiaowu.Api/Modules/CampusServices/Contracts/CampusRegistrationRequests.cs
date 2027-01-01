using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.CampusServices.Contracts;

public sealed record ProjectRequest(string Code, string Name, string? Description, Guid? CollegeId, DateTime RegistrationStartsAt, DateTime RegistrationEndsAt, int Capacity, decimal FeeAmount, bool RequiresReview, CampusRegistrationProjectStatus Status, string? ContactName, string? ContactPhone, string? Notes);
public sealed record ApplyRequest(string? Note);
public sealed record ReviewRequest(bool Approved, string? Comment);
public sealed record OfflinePaymentRequest(string? ReferenceNumber, string? Note);
public sealed record WalletAdjustmentRequest(decimal Amount, string? Reason);

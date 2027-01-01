namespace Jiaowu.Api.Modules.Operations.Contracts;

public sealed record ActivateLicenseRequest(string Code);
public sealed record LicenseStatus(string MachineCode, bool IsLicensed, DateTime? ExpiresAt,
    string? Type, bool IsExpired, string? MaintenanceOrganization);
public sealed record OnlineLicenseRequest(int Years = 1, bool IsAnnual = true, string? MaintenanceOrganization = null);
public sealed record OnlineLicenseIssueRequest(string MachineCode, int Years, bool IsAnnual, string MaintenanceOrganization);
public sealed record OnlineLicenseIssueResponse(string ActivationCode, string Type, DateTime ExpiresAtUtc);
public sealed record OnlineLicenseActivationResult(string ActivationCode, LicenseStatus Status);

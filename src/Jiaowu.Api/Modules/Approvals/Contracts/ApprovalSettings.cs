namespace Jiaowu.Api.Modules.Approvals.Contracts;

public sealed record ApprovalWindowSetting(string Type, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt);
public sealed record ApprovalArchiveDepartments(string Type, string[] Departments);

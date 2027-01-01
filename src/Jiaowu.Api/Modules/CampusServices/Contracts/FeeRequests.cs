namespace Jiaowu.Api.Modules.CampusServices.Contracts;

public sealed record FeeItemRequest(string Name, string? Description, decimal[] PresetAmounts, bool AllowCustomAmount, bool IsEnabled);
public sealed record FeePayRequest(decimal Amount, Guid RequestId);

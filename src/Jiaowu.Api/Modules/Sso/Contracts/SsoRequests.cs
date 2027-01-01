using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Sso.Contracts;

public sealed record SsoSettingsResponse(
    bool Enabled,
    string DisplayName,
    string CallbackUrl);

public sealed record SsoExchangeRequest(
    [Required, MinLength(20), MaxLength(200)] string Code,
    bool IsNativeApp = false,
    string? NativeState = null);

public sealed record SsoBindingInfoResponse(
    string ProviderDisplayName,
    string ExternalUserName);

public sealed record SsoBindRequest(
    [Required, MinLength(20), MaxLength(200)] string Code,
    [Required, MaxLength(100)] string UserName,
    [Required, MaxLength(100)] string Password,
    bool IsNativeApp = false,
    string? NativeState = null);

public sealed record SsoAccountResponse(
    bool Enabled,
    string ProviderDisplayName,
    bool IsBound,
    string CallbackUrl);

public sealed record SsoBindingStartResponse(string LoginUrl);

public sealed record SsoUnbindRequest(
    [Required, MaxLength(100)] string Password);

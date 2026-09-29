using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Branding;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/auth/security")]
public sealed class AccountSecurityController(
    UserManager<ApplicationUser> userManager,
    BrandingOptions brandingOptions) : ControllerBase
{
    [HttpGet("totp")]
    public async Task<ActionResult> GetTotpStatus()
    {
        var user = await CurrentUserAsync();
        return user is null ? Unauthorized() : Ok(new { enabled = user.TwoFactorEnabled });
    }

    [HttpPost("totp/setup")]
    public async Task<ActionResult<TotpSetupResponse>> SetupTotp(PasswordConfirmationRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
            return Unauthorized(PasswordProblem());

        await userManager.ResetAuthenticatorKeyAsync(user);
        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key)) return Problem("无法创建验证器密钥。");
        var issuer = brandingOptions.ShortName;
        var account = Uri.EscapeDataString(user.UserName ?? user.Id.ToString("D"));
        var label = Uri.EscapeDataString($"{issuer}:{user.UserName}");
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits=6";
        return Ok(new TotpSetupResponse(key, uri));
    }

    [HttpPost("totp/enable")]
    public async Task<ActionResult<RecoveryCodesResponse>> EnableTotp(TotpEnableRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        if (!await userManager.VerifyTwoFactorTokenAsync(user,
                TokenOptions.DefaultAuthenticatorProvider, request.Code.Replace(" ", string.Empty)))
        {
            ModelState.AddModelError("code", "验证码不正确或已过期。");
            return ValidationProblem(ModelState);
        }

        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        return Ok(new RecoveryCodesResponse((codes ?? []).ToArray()));
    }

    [HttpPost("totp/disable")]
    public async Task<IActionResult> DisableTotp(PasswordConfirmationRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
            return Unauthorized(PasswordProblem());
        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);
        return NoContent();
    }

    private async Task<ApplicationUser?> CurrentUserAsync()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return id is null ? null : await userManager.FindByIdAsync(id);
    }

    private static ProblemDetails PasswordProblem() => new()
    {
        Title = "验证失败", Detail = "当前密码不正确。", Status = StatusCodes.Status401Unauthorized,
    };
}

public sealed record PasswordConfirmationRequest([Required, MaxLength(100)] string CurrentPassword);
public sealed record TotpEnableRequest([Required, MinLength(6), MaxLength(12)] string Code);
public sealed record TotpSetupResponse(string Secret, string OtpauthUri);
public sealed record RecoveryCodesResponse(string[] RecoveryCodes);

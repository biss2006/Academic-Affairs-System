using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Jiaowu.Api.Modules.Sso.Application;
using Jiaowu.Api.Modules.Sso.Contracts;

namespace Jiaowu.Api.Controllers;

public sealed partial class SsoController
{
    [AllowAnonymous]
    [EnableRateLimiting("public-auth")]
    [HttpGet("binding")]
    public async Task<ActionResult<SsoBindingInfoResponse>> BindingInfo(
        [FromQuery, Required, MinLength(20), MaxLength(200)] string code,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.Disabled"), StatusCodes.Status404NotFound);

        var ticket = await Tickets.ReadBindingTicketAsync(code, cancellationToken);
        if (ticket is null)
            return SsoProblem(
                SharedResourceText.Get("Sso.Messages.BindingExpired"),
                StatusCodes.Status401Unauthorized);

        return new SsoBindingInfoResponse(_options.DisplayName, ticket.ExternalUserName);
    }

    [AllowAnonymous]
    [EnableRateLimiting("public-auth")]
    [HttpPost("bind")]
    public async Task<ActionResult<LoginResponse>> Bind(
        SsoBindRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.Disabled"), StatusCodes.Status404NotFound);

        var ticket = await Tickets.ReadBindingTicketAsync(request.Code, cancellationToken);
        if (ticket is null || !SsoTickets.NativeStateMatches(ticket.NativeState, request.NativeState))
            return SsoProblem(
                SharedResourceText.Get("Sso.Messages.BindingExpired"),
                StatusCodes.Status401Unauthorized);

        var user = await Accounts.VerifyLocalAsync(request.UserName, request.Password);
        if (user is null) return InvalidLocalCredentials();

        var error = await Identities.LinkSsoIdentityAsync(user, ticket.Subject, checkExistingLinks: true);
        if (error is not null)
            return BindingConflict(error switch
            {
                "identity_already_bound" => SharedResourceText.Get("Sso.Messages.IdentityAlreadyBound"),
                "account_already_bound" => SharedResourceText.Get("Sso.Messages.AccountAlreadyBound"),
                _ => SharedResourceText.Get("Sso.Messages.LinkFailed")
            });

        await userManager.ResetAccessFailedCountAsync(user);
        user.LastLoginAt = DateTime.UtcNow;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.UpdateFailed"), StatusCodes.Status500InternalServerError);

        await Tickets.RemoveBindingAsync(request.Code, cancellationToken);
        return await StartSessionAsync(user, request.IsNativeApp, cancellationToken);
    }

    [Authorize]
    [HttpGet("account")]
    public async Task<ActionResult<SsoAccountResponse>> Account()
    {
        var user = await CurrentUserAsync();
        if (user is null)
            return Unauthorized();

        var login = (await userManager.GetLoginsAsync(user))
            .SingleOrDefault(x => x.LoginProvider == SsoAuthSchemes.LoginProvider);
        return new SsoAccountResponse(
            _options.Enabled,
            _options.DisplayName,
            login is not null,
            EffectiveCallbackUrl());
    }

    [Authorize]
    [HttpPost("prepare-binding")]
    public async Task<ActionResult<SsoBindingStartResponse>> PrepareBinding(
        CancellationToken cancellationToken,
        [FromQuery] bool nativeApp = false,
        [FromQuery] string? nativeState = null)
    {
        if (!_options.Enabled)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.Disabled"), StatusCodes.Status404NotFound);

        var user = await CurrentUserAsync();
        if (user is null || !user.IsEnabled || await userManager.IsLockedOutAsync(user))
            return Unauthorized();
        if ((await userManager.GetLoginsAsync(user))
            .Any(x => x.LoginProvider == SsoAuthSchemes.LoginProvider))
        {
            return BindingConflict(SharedResourceText.Get("Sso.Messages.UnbindFirst"));
        }

        var intentCode = await Tickets.IssueIntentAsync(user.Id, cancellationToken);
        var loginUrl = Url.Action(
            nameof(Login),
            values: new
            {
                returnUrl = "/account",
                bindingIntent = intentCode,
                nativeApp,
                nativeState,
                captchaId = (string?)null,
                captchaCode = (string?)null
            })!;
        return new SsoBindingStartResponse(loginUrl);
    }

    [Authorize]
    [EnableRateLimiting("public-auth")]
    [HttpPost("unbind")]
    public async Task<IActionResult> Unbind(SsoUnbindRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null || !user.IsEnabled || await userManager.IsLockedOutAsync(user))
            return Unauthorized();
        return await Accounts.UnbindAsync(user, request.Password) switch
        {
            UnbindStatus.NoPassword => BindingConflict(SharedResourceText.Get("Sso.Messages.NoPassword")),
            UnbindStatus.InvalidPassword => InvalidLocalCredentials(),
            UnbindStatus.Removed => NoContent(),
            _ => SsoProblem(SharedResourceText.Get("Sso.Messages.UnbindFailed"), StatusCodes.Status500InternalServerError)
        };
    }

    private async Task<ApplicationUser?> CurrentUserAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return userId is null ? null : await userManager.FindByIdAsync(userId);
    }
}

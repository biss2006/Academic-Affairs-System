using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using CaptchaKit.AspNetCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Jiaowu.Api.Modules.Sso.Application;
using Jiaowu.Api.Modules.Sso.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/auth/sso")]
public sealed partial class SsoController(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IAuthSessionService authSessionService,
    IDistributedCache cache,
    ICaptchaKitService captcha,
    IOptions<SsoOptions> options,
    ILogger<SsoController> logger) : ControllerBase
{
    private const string BindingIntentProperty = "sso-binding-intent";
    private const string NativeAppProperty = "sso-native-app";
    private const string NativeAppStateProperty = "sso-native-app-state";
    private readonly SsoOptions _options = options.Value;
    private SsoTickets Tickets => new(cache);
    private SsoIdentities Identities => new(userManager, _options, Tickets);
    private SsoAccounts Accounts => new(userManager, authSessionService);

    [AllowAnonymous]
    [HttpGet("settings")]
    public ActionResult<SsoSettingsResponse> Settings() =>
        new SsoSettingsResponse(
            _options.Enabled,
            _options.DisplayName,
            EffectiveCallbackUrl());

    [AllowAnonymous]
    [EnableRateLimiting("public-auth")]
    [HttpGet("login")]
    public async Task<IActionResult> Login(
        [FromQuery] string? returnUrl = null,
        [FromQuery] string? bindingIntent = null,
        [FromQuery] bool nativeApp = false,
        [FromQuery] string? nativeState = null,
        [FromQuery] string? captchaId = null,
        [FromQuery] string? captchaCode = null,
        CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.Disabled"), StatusCodes.Status404NotFound);

        var safeReturnUrl = NormalizeReturnUrl(returnUrl);
        if (string.IsNullOrWhiteSpace(bindingIntent) &&
            (string.IsNullOrWhiteSpace(captchaId) ||
             string.IsNullOrWhiteSpace(captchaCode) ||
             !await captcha.VerifyAsync(captchaId, captchaCode, cancellationToken: cancellationToken)))
        {
            return Unauthorized(AuthController.LoginCaptchaProblem());
        }
        var properties = new AuthenticationProperties();
        if (nativeApp)
        {
            if (!SsoTickets.IsValidNativeState(nativeState))
                return SsoProblem(SharedResourceText.Get("Sso.Messages.NativeStateExpired"), StatusCodes.Status400BadRequest);
            properties.Items[NativeAppProperty] = bool.TrueString;
            properties.Items[NativeAppStateProperty] = nativeState!;
        }
        if (!string.IsNullOrWhiteSpace(bindingIntent))
        {
            var targetUserId = await Tickets.IntentUserAsync(bindingIntent, cancellationToken);
            if (targetUserId is null)
                return RedirectToFrontendError("binding_intent_expired", "/account");
            properties.Items[BindingIntentProperty] = bindingIntent;
        }
        var completeUrl = Url.Action(
            nameof(Complete),
            values: new { returnUrl = safeReturnUrl })!;
        properties.RedirectUri = completeUrl;
        try
        {
            await HttpContext.ChallengeAsync(SsoAuthSchemes.Keycloak, properties);
            return new EmptyResult();
        }
        catch (OpenIdConnectProtocolException exception)
        {
            logger.LogWarning(
                exception,
                "Keycloak 拒绝了 OIDC 授权请求。当前回调地址为 {CallbackUrl}",
                EffectiveCallbackUrl());
            return RedirectToFrontendError(
                "configuration_error",
                string.IsNullOrWhiteSpace(bindingIntent) ? "/login" : "/account");
        }
    }

    [AllowAnonymous]
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpGet("complete")]
    public async Task<ActionResult> Complete(
        [FromQuery] string? returnUrl,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.Disabled"), StatusCodes.Status404NotFound);

        var authentication = await HttpContext.AuthenticateAsync(
            SsoAuthSchemes.ExternalCookie);
        if (!authentication.Succeeded || authentication.Principal is null)
            return RedirectToFrontendError("authentication_failed");

        var principal = authentication.Principal;
        var subject = principal.FindFirstValue("sub") ??
                      principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject))
            return RedirectToFrontendError("missing_subject");

        var bindingIntent =
            authentication.Properties is { } authenticationProperties &&
            authenticationProperties.Items.TryGetValue(
                BindingIntentProperty,
                out var storedBindingIntent)
                ? storedBindingIntent
                : null;
        var nativeApp = authentication.Properties is { } externalProperties &&
                        externalProperties.Items.TryGetValue(NativeAppProperty, out var nativeAppValue) &&
                        bool.TryParse(nativeAppValue, out var isNativeApp) &&
                        isNativeApp;
        var nativeState = authentication.Properties is { } nativeProperties &&
                          nativeProperties.Items.TryGetValue(NativeAppStateProperty, out var storedNativeState)
            ? storedNativeState
            : null;
        var (user, error) = await Identities.ResolveAsync(principal, subject, bindingIntent, cancellationToken);
        if (error is not null)
            return RedirectToFrontendError(error, string.IsNullOrWhiteSpace(bindingIntent) ? "/login" : "/account");

        if (user is null)
        {
            var externalUserName =
                principal.FindFirstValue(_options.UserNameClaim)?.Trim() ??
                principal.FindFirstValue("name")?.Trim() ??
                subject;
            var bindingCode = await Tickets.IssueBindingAsync(
                new SsoBindingTicket(subject, externalUserName, nativeState), cancellationToken);
            await HttpContext.SignOutAsync(SsoAuthSchemes.ExternalCookie);

            var bindingPage = BuildFrontendUrl("/sso/bind", nativeApp) +
                $"?code={Uri.EscapeDataString(bindingCode)}" +
                $"&redirect={Uri.EscapeDataString(NormalizeReturnUrl(returnUrl))}";
            return Redirect(bindingPage);
        }
        if (!user.IsEnabled || await userManager.IsLockedOutAsync(user))
            return RedirectToFrontendError("account_disabled");

        user.LastLoginAt = DateTime.UtcNow;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
            return RedirectToFrontendError("account_update_failed");

        var exchangeCode = await Tickets.IssueExchangeAsync(new SsoExchangeTicket(user.Id, nativeState), cancellationToken);
        await HttpContext.SignOutAsync(SsoAuthSchemes.ExternalCookie);

        var callback = BuildFrontendUrl("/sso/callback", nativeApp) +
            $"?code={Uri.EscapeDataString(exchangeCode)}" +
            $"&redirect={Uri.EscapeDataString(NormalizeReturnUrl(returnUrl))}";
        return Redirect(callback);
    }

    [AllowAnonymous]
    [EnableRateLimiting("public-auth")]
    [HttpPost("exchange")]
    public async Task<ActionResult<LoginResponse>> Exchange(
        SsoExchangeRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return SsoProblem(SharedResourceText.Get("Sso.Messages.Disabled"), StatusCodes.Status404NotFound);

        var ticket = await Tickets.TakeExchangeAsync(request.Code, request.NativeState, cancellationToken);
        if (ticket is null)
            return SsoProblem(
                SharedResourceText.Get("Sso.Messages.ExchangeExpired"),
                StatusCodes.Status401Unauthorized);

        var user = await userManager.FindByIdAsync(ticket.UserId.ToString("D"));
        if (user is null || !user.IsEnabled || await userManager.IsLockedOutAsync(user))
            return SsoProblem(
                SharedResourceText.Get("Sso.Messages.AccountUnavailable"),
                StatusCodes.Status401Unauthorized);

        return await StartSessionAsync(user, request.IsNativeApp, cancellationToken);
    }

    private async Task<ActionResult<LoginResponse>> StartSessionAsync(
        ApplicationUser user, bool nativeApp, CancellationToken cancellationToken)
    {
        var session = await Accounts.StartSessionAsync(user, nativeApp, cancellationToken);
        return await AuthController.CreateLoginResponseAsync(db, session, cancellationToken);
    }

    internal static string NormalizeReturnUrl(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl) &&
        returnUrl.StartsWith('/') &&
        !returnUrl.StartsWith("//", StringComparison.Ordinal)
            ? returnUrl
            : "/dashboard";

    private string BuildFrontendUrl(string path, bool nativeApp = false)
    {
        if (nativeApp)
            return "mingxu://open" + path;
        return string.IsNullOrWhiteSpace(_options.FrontendBaseUrl)
            ? path
            : _options.FrontendBaseUrl.TrimEnd('/') + path;
    }

    private RedirectResult RedirectToFrontendError(
        string error,
        string path = "/login") =>
        Redirect(BuildFrontendUrl(path) +
                 $"?ssoError={Uri.EscapeDataString(error)}");

    private string EffectiveCallbackUrl()
    {
        if (!string.IsNullOrWhiteSpace(_options.CallbackUrl))
            return _options.CallbackUrl;
        return $"{Request.Scheme}://{Request.Host}{Request.PathBase}/signin-keycloak";
    }

    private UnauthorizedObjectResult InvalidLocalCredentials() =>
        Unauthorized(new ProblemDetails
        {
            Title = SharedResourceText.Get("Sso.Messages.BindingFailed"),
            Detail = SharedResourceText.Get("Sso.Messages.InvalidCredentialsOrDisabled"),
            Status = StatusCodes.Status401Unauthorized
        });

    private ObjectResult BindingConflict(string detail) =>
        SsoProblem(detail, StatusCodes.Status409Conflict);

    private ObjectResult SsoProblem(string detail, int status) =>
        StatusCode(status, new ProblemDetails
        {
            Title = SharedResourceText.Get("Sso.Messages.SsoFailed"),
            Detail = detail,
            Status = status
        });
}

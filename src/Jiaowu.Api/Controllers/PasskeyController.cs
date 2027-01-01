using Jiaowu.Api.Modules.Identity.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/auth/passkeys")]
public sealed class PasskeyController(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IFido2 fido2,
    IPasskeyCeremonyStore ceremonies,
    IAuthSessionService authSessionService,
    IOptions<PasskeyOptions> options) : ControllerBase
{
    private readonly PasskeyOptions _options = options.Value;
    private PasskeyCommands Commands => new(db, userManager, fido2, ceremonies, authSessionService);

    [AllowAnonymous]
    [HttpGet("settings")]
    public ActionResult GetSettings() => Ok(new
    {
        _options.Enabled,
        RelyingPartyName = _options.Enabled ? _options.RelyingPartyName : null
    });

    [Authorize]
    [HttpGet]
    public async Task<ActionResult> GetCredentials(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var items = await db.PasskeyCredentials.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.LastUsedAt ?? x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                x.FriendlyName,
                x.Transports,
                x.IsBackupEligible,
                x.IsBackedUp,
                x.CreatedAt,
                x.LastUsedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(new { Enabled = _options.Enabled, Items = items });
    }

    [Authorize]
    [HttpPost("registration/options")]
    [EnableRateLimiting("sensitive-auth")]
    public async Task<ActionResult> RegistrationOptions(
        PasskeyRegistrationOptionsRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled) return PasskeysDisabled();
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        if (!await SensitiveOperationVerification.PasswordAsync(userManager, user, request.CurrentPassword))
            return Unauthorized(PasswordProblem());
        var credentials = await db.PasskeyCredentials.AsNoTracking()
            .Where(x => x.UserId == user.Id).ToListAsync(cancellationToken);
        if (credentials.Count >= _options.MaximumCredentialsPerUser)
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("Passkey.Messages.LimitReached"),
                Detail = SharedResourceText.Get("Passkey.Credentials.AccountLimit", _options.MaximumCredentialsPerUser),
                Status = StatusCodes.Status409Conflict
            });

        var fidoUser = new Fido2User
        {
            Id = user.Id.ToByteArray(),
            Name = user.UserName ?? user.Id.ToString("D"),
            DisplayName = user.DisplayName
        };
        var createOptions = fido2.RequestNewCredential(new RequestNewCredentialParams
        {
            User = fidoUser,
            ExcludeCredentials = credentials.Select(x =>
                    new PublicKeyCredentialDescriptor(
                        WebEncoders.Base64UrlDecode(x.CredentialId)))
                .ToArray(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Required,
                UserVerification = UserVerificationRequirement.Required
            },
            AttestationPreference = AttestationConveyancePreference.None,
            Extensions = new AuthenticationExtensionsClientInputs
            {
                CredProps = true
            }
        });
        var ceremonyId = await ceremonies.CreateAsync(new PasskeyCeremony(
            PasskeyCeremonyKind.Registration,
            user.Id,
            false,
            request.FriendlyName.Trim(),
            createOptions.ToJson()), cancellationToken);
        return Ok(new { CeremonyId = ceremonyId, Options = createOptions });
    }

    [Authorize]
    [HttpPost("registration/complete")]
    public async Task<ActionResult> CompleteRegistration(
        PasskeyRegistrationCompleteRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled) return PasskeysDisabled();
        try
        {
            var result = await Commands.RegisterAsync(CurrentUserId(), request.CeremonyId, request.Credential, cancellationToken);
            return result switch
            {
                PasskeyResult.InvalidCeremony => InvalidCeremony(),
                PasskeyResult.InvalidCredential => InvalidCredential(),
                PasskeyResult.Registered(var credential) => Ok(new { credential.Id, credential.FriendlyName }),
                _ => throw new InvalidOperationException()
            };
        }
        catch (DbUpdateException)
        {
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("Passkey.Messages.AlreadyExistsTitle"),
                Detail = SharedResourceText.Get("Passkey.Messages.AlreadyBound"),
                Status = StatusCodes.Status409Conflict
            });
        }
    }

    [AllowAnonymous]
    [EnableRateLimiting("public-auth")]
    [HttpPost("login/options")]
    public async Task<ActionResult> LoginOptions(
        PasskeyLoginOptionsRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled) return PasskeysDisabled();
        var assertionOptions = fido2.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [],
            UserVerification = UserVerificationRequirement.Required
        });
        var ceremonyId = await ceremonies.CreateAsync(new PasskeyCeremony(
            PasskeyCeremonyKind.Authentication,
            null,
            request.IsNativeApp,
            null,
            assertionOptions.ToJson()), cancellationToken);
        return Ok(new { CeremonyId = ceremonyId, Options = assertionOptions });
    }

    [AllowAnonymous]
    [EnableRateLimiting("public-auth")]
    [HttpPost("login/complete")]
    public async Task<ActionResult<LoginResponse>> CompleteLogin(
        PasskeyLoginCompleteRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled) return PasskeysDisabled();
        var result = await Commands.AuthenticateAsync(request.CeremonyId, request.Credential, cancellationToken);
        return result switch
        {
            PasskeyResult.InvalidCeremony => InvalidCeremony(),
            PasskeyResult.InvalidCredential => InvalidCredential(),
            PasskeyResult.Denied => Unauthorized(LoginProblem()),
            PasskeyResult.Authenticated(var session) => await AuthController.CreateLoginResponseAsync(
                db, session, cancellationToken),
            _ => throw new InvalidOperationException()
        };
    }

    [Authorize]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Rename(
        Guid id,
        RenamePasskeyRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        return await Commands.RenameAsync(id, userId, request.FriendlyName, cancellationToken)
            ? NoContent() : NotFound();
    }

    [Authorize]
    [HttpDelete("{id:guid}")]
    [EnableRateLimiting("sensitive-auth")]
    public async Task<IActionResult> Delete(
        Guid id,
        PasswordConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        if (!await SensitiveOperationVerification.PasswordAsync(userManager, user, request.CurrentPassword))
            return Unauthorized(PasswordProblem());
        return await Commands.DeleteAsync(id, user.Id, cancellationToken) ? NoContent() : NotFound();
    }

    private Guid? CurrentUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }

    private async Task<ApplicationUser?> CurrentUserAsync()
    {
        var id = CurrentUserId();
        return id.HasValue
            ? await userManager.FindByIdAsync(id.Value.ToString("D"))
            : null;
    }

    private ObjectResult PasskeysDisabled() => StatusCode(
        StatusCodes.Status503ServiceUnavailable,
        new ProblemDetails
        {
            Title = SharedResourceText.Get("Passkey.Messages.DisabledTitle"),
            Detail = SharedResourceText.Get("Passkey.Messages.SiteNotConfigured"),
            Status = StatusCodes.Status503ServiceUnavailable
        });

    private ActionResult InvalidCeremony() => BadRequest(new ProblemDetails
    {
        Title = SharedResourceText.Get("Passkey.Messages.RequestExpiredTitle"),
        Detail = SharedResourceText.Get("Passkey.Messages.InvalidRequest"),
        Status = StatusCodes.Status400BadRequest
    });

    private ActionResult InvalidCredential() => BadRequest(new ProblemDetails
    {
        Title = SharedResourceText.Get("Passkey.Messages.VerificationFailedTitle"),
        Detail = SharedResourceText.Get("Passkey.Messages.InvalidCredential"),
        Status = StatusCodes.Status400BadRequest
    });

    private static ProblemDetails PasswordProblem() => new()
    {
        Title = SharedResourceText.Get("Passkey.Messages.VerificationFailed"),
        Detail = SharedResourceText.Get("Passkey.Messages.PasswordIncorrect"),
        Status = StatusCodes.Status401Unauthorized
    };

    private static ProblemDetails LoginProblem() => new()
    {
        Title = SharedResourceText.Get("Passkey.Messages.SignInFailed"),
        Detail = SharedResourceText.Get("Passkey.Messages.PasskeyInvalidOrAccountDisabled"),
        Status = StatusCodes.Status401Unauthorized
    };
}

public sealed record PasskeyRegistrationOptionsRequest(
    [Required, MaxLength(100)] string CurrentPassword,
    [Required, MinLength(1), MaxLength(100)] string FriendlyName);

public sealed record PasskeyRegistrationCompleteRequest(
    [Required, MaxLength(100)] string CeremonyId,
    [Required] AuthenticatorAttestationRawResponse Credential);

public sealed record PasskeyLoginOptionsRequest(
    bool IsNativeApp = false);

public sealed record PasskeyLoginCompleteRequest(
    [Required, MaxLength(100)] string CeremonyId,
    [Required] AuthenticatorAssertionRawResponse Credential);

public sealed record RenamePasskeyRequest(
    [Required, MinLength(1), MaxLength(100)] string FriendlyName);

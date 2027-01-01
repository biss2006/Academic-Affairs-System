using System.Text;
using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Fido2NetLib;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

public partial class Program
{
    internal static JwtOptions AddIdentityServices(
        WebApplicationBuilder builder)
    {
        builder.Services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<ApplicationRole>()
            .AddTokenProvider<AuthenticatorTokenProvider<ApplicationUser>>(
                TokenOptions.DefaultAuthenticatorProvider)
            .AddEntityFrameworkStores<AppDbContext>();

        var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
            ?? throw new InvalidOperationException("缺少 Jwt 配置。");
        if (Encoding.UTF8.GetByteCount(jwtOptions.Key) < 32 ||
            jwtOptions.Key.Contains("REPLACE", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Jwt:Key 必须配置为至少 32 字节的随机生产密钥，不能使用示例值。");
        }
        if (jwtOptions.AccessTokenMinutes is < 1 or > 30 ||
            jwtOptions.WebIdleMinutes is < 5 or > 1440 ||
            jwtOptions.AppIdleMinutes is < 60 or > 43200 ||
            jwtOptions.AccessTokenMinutes > jwtOptions.WebIdleMinutes)
        {
            throw new InvalidOperationException(
                "Jwt 访问令牌或 Web/App 空闲有效期配置超出允许范围。");
        }

        builder.Services.Configure<JwtOptions>(
            builder.Configuration.GetSection(JwtOptions.SectionName));
        builder.Services.Configure<SsoOptions>(
            builder.Configuration.GetSection(SsoOptions.SectionName));
        var passkeyOptions = builder.Configuration
            .GetSection(PasskeyOptions.SectionName).Get<PasskeyOptions>() ?? new PasskeyOptions();
        passkeyOptions.Validate();
        builder.Services.Configure<PasskeyOptions>(
            builder.Configuration.GetSection(PasskeyOptions.SectionName));
        builder.Services.AddSingleton<IFido2>(new Fido2(passkeyOptions.CreateConfiguration()));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ITokenService, TokenService>();
        builder.Services.AddScoped<AccessSessionValidator>();
        builder.Services.AddScoped<IAuthSessionService, AuthSessionService>();
        builder.Services.AddSingleton<ITwoFactorLoginTicketService, TwoFactorLoginTicketService>();
        builder.Services.AddSingleton<StudentActivationTicketService>();
        builder.Services.AddScoped<IPasskeyCeremonyStore, PasskeyCeremonyStore>();
        builder.Services.AddScoped<ICurrentUserDataScope, CurrentUserDataScope>();
        return jwtOptions;
    }

    internal static void AddAccessPolicies(
        WebApplicationBuilder builder,
        JwtOptions jwtOptions,
        SsoOptions ssoOptions)
    {
        var authentication = builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidAudience = jwtOptions.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtOptions.Key)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var userId = context.Principal?.FindFirstValue(
                            System.Security.Claims.ClaimTypes.NameIdentifier);
                        var tokenStamp = context.Principal?.FindFirstValue(
                            TokenService.SecurityStampClaim);
                        if (string.IsNullOrWhiteSpace(userId) || tokenStamp is null)
                        {
                            context.Fail("访问令牌缺少权限版本，请重新登录。");
                            return;
                        }

                        var userManager = context.HttpContext.RequestServices
                            .GetRequiredService<UserManager<ApplicationUser>>();
                        var user = await userManager.FindByIdAsync(userId);
                        if (user is null || !user.IsEnabled ||
                            await userManager.IsLockedOutAsync(user) ||
                            !string.Equals(
                                user.SecurityStamp ?? string.Empty,
                                tokenStamp,
                                StringComparison.Ordinal))
                        {
                            context.Fail("账号状态或权限已经变化，请重新登录。");
                            return;
                        }

                        var sessionId = context.Principal?.FindFirstValue(TokenService.SessionIdClaim);
                        var sessionValidator = context.HttpContext.RequestServices.GetRequiredService<AccessSessionValidator>();
                        if (!await sessionValidator.IsActiveAsync(userId, sessionId, context.HttpContext.RequestAborted))
                            context.Fail("登录会话已失效，请重新登录。");
                    }
                };
            })
            .AddCookie(SsoAuthSchemes.ExternalCookie, options =>
            {
                options.Cookie.Name = "__Host-jiaowu-sso";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            });
        if (ssoOptions.Enabled)
        {
            authentication.AddOpenIdConnect(SsoAuthSchemes.Keycloak, options =>
            {
                options.Authority = ssoOptions.Authority.TrimEnd('/');
                options.ClientId = ssoOptions.ClientId;
                options.ClientSecret = ssoOptions.ClientSecret;
                options.SignInScheme = SsoAuthSchemes.ExternalCookie;
                options.ResponseType = "code";
                options.UsePkce = true;
                options.SaveTokens = false;
                options.RequireHttpsMetadata = ssoOptions.RequireHttpsMetadata;
                options.CallbackPath = "/signin-keycloak";
                options.GetClaimsFromUserInfoEndpoint = true;
                options.MapInboundClaims = false;
                options.ClaimActions.MapUniqueJsonKey(
                    ssoOptions.UserNameClaim,
                    ssoOptions.UserNameClaim);
                options.TokenValidationParameters.NameClaimType = ssoOptions.UserNameClaim;
                options.Events.OnRedirectToIdentityProvider = context =>
                {
                    if (!string.IsNullOrWhiteSpace(ssoOptions.CallbackUrl))
                        context.ProtocolMessage.RedirectUri = ssoOptions.CallbackUrl;
                    return Task.CompletedTask;
                };
                options.Events.OnRemoteFailure = context =>
                {
                    context.HandleResponse();
                    var loginUrl = string.IsNullOrWhiteSpace(ssoOptions.FrontendBaseUrl)
                        ? "/login"
                        : ssoOptions.FrontendBaseUrl.TrimEnd('/') + "/login";
                    context.Response.Redirect(loginUrl + "?ssoError=authentication_failed");
                    return Task.CompletedTask;
                };
            });
        }
        builder.Services.AddAuthorization(options =>
        {
            // API endpoints are private by default. Public endpoints must make that
            // decision explicit with [AllowAnonymous], preventing newly added actions
            // from being exposed because an attribute was forgotten.
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            foreach (var permission in RolePermissionCatalog.Permissions)
            {
                options.AddPolicy(permission.Code, policy =>
                    policy.RequireAuthenticatedUser()
                        .RequireAssertion(context =>
                            RolePermissionCatalog.HasPermission(
                                context.User,
                                permission.Code)));
            }
        });
    }
}

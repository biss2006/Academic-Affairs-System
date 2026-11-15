using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Jiaowu.Api.Domain.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Jiaowu.Api.Infrastructure.Auth;

public interface ITokenService
{
    AccessTokenResult Create(ApplicationUser user, IEnumerable<string> roles, Guid sessionId);
}

public sealed record AccessTokenResult(string Token, DateTime ExpiresAt);

public sealed class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    public const string SecurityStampClaim = "security_stamp";
    public const string SessionIdClaim = "session_id";
    private readonly JwtOptions _options = options.Value;

    public AccessTokenResult Create(ApplicationUser user, IEnumerable<string> roles, Guid sessionId)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.UserName ?? string.Empty),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new("display_name", user.DisplayName),
            new(SecurityStampClaim, user.SecurityStamp ?? string.Empty),
            new(SessionIdClaim, sessionId.ToString("D"))
        };

        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        if (user.CollegeId is { } collegeId)
        {
            claims.Add(new Claim("college_id", collegeId.ToString()));
        }

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key)),
            SecurityAlgorithms.HmacSha256);

        var expiresAt = DateTime.UtcNow.AddMinutes(_options.AccessTokenMinutes);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return new AccessTokenResult(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt);
    }
}

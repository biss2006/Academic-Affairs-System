using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http;

namespace Jiaowu.Api.Tests;

public sealed class DataScopeTests
{
    [Theory]
    [InlineData(SystemRoles.Student, null, DataScope.Self)]
    [InlineData(SystemRoles.Counselor, SystemRoles.Teacher, DataScope.Class)]
    [InlineData(SystemRoles.CollegeAdmin, SystemRoles.Counselor, DataScope.College)]
    [InlineData(SystemRoles.SuperAdmin, SystemRoles.CollegeAdmin, DataScope.All)]
    [InlineData(SystemRoles.AcademicAdmin, SystemRoles.Student, DataScope.All)]
    public void Resolver_UsesHighestScope(
        string firstRole,
        string? secondRole,
        DataScope expected)
    {
        var roles = secondRole is null
            ? [firstRole]
            : new[] { firstRole, secondRole };

        Assert.Equal(expected, EffectiveDataScopeResolver.Resolve(roles));
    }

    [Fact]
    public void CurrentScope_ReadsIdentityAndCollegeClaims()
    {
        var userId = Guid.NewGuid();
        var collegeId = Guid.NewGuid();
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, "院系管理员"),
            new Claim(ClaimTypes.Role, SystemRoles.CollegeAdmin),
            new Claim("college_id", collegeId.ToString())
        };
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
            }
        };

        var current = new CurrentUserDataScope(accessor).Current;

        Assert.Equal(userId, current.UserId);
        Assert.Equal(collegeId, current.CollegeId);
        Assert.Equal(DataScope.College, current.Scope);
        Assert.True(current.CanAccessCollege(collegeId));
        Assert.False(current.CanAccessCollege(Guid.NewGuid()));
    }
}

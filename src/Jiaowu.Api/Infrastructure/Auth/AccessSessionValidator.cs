using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Auth;

public sealed class AccessSessionValidator(AppDbContext db)
{
    public Task<bool> IsActiveAsync(string? userId, string? sessionId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(userId, out var user) || !Guid.TryParse(sessionId, out var session))
            return Task.FromResult(false);
        var now = DateTime.UtcNow;
        return db.RefreshSessions.AsNoTracking().AnyAsync(x => x.Id == session && x.UserId == user &&
            x.RevokedAt == null && x.ExpiresAt > now, cancellationToken);
    }
}

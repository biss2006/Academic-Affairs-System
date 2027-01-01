using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Auth;

internal sealed class CampusRegistrationAccess(AppDbContext db, CurrentUserScope current)
{
    public bool CanManageCollege(Guid? collegeId) =>
        current.RestrictedCollegeId is not { } restricted || collegeId is null || collegeId == restricted;

    public Task<int> ConfirmedCountAsync(Guid projectId, CancellationToken ct) =>
        db.CampusRegistrationApplications.CountAsync(x =>
            x.ProjectId == projectId && x.Status == CampusRegistrationApplicationStatus.Confirmed, ct);
}

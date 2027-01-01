using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Queries;

internal sealed class CampusRegistrationQueries(AppDbContext db, CurrentUserScope current)
{
    public async Task<CampusResult> GetProjects(string? keyword, CancellationToken ct)
    {
        var source = ScopedProjects().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
            source = source.Where(x => x.Name.Contains(keyword) || x.Code.Contains(keyword));
        if (current.IsInRole(SystemRoles.Student))
            source = source.Where(x => x.Status == CampusRegistrationProjectStatus.Published);
        var now = DateTime.UtcNow;
        return CampusResult.Found(await source.OrderByDescending(x => x.RegistrationEndsAt).Select(x => new
        {
            x.Id, x.Code, x.Name, x.Description, x.RegistrationStartsAt, x.RegistrationEndsAt,
            x.Capacity, x.FeeAmount, x.RequiresReview, x.Status, x.ContactName, x.ContactPhone, x.Notes,
            CollegeName = x.College == null ? "全校" : x.College.Name,
            ConfirmedCount = x.Applications.Count(a => a.Status == CampusRegistrationApplicationStatus.Confirmed),
            IsAvailableNow = x.Status == CampusRegistrationProjectStatus.Published && now >= x.RegistrationStartsAt && now <= x.RegistrationEndsAt
        }).ToListAsync(ct));
    }

    public async Task<CampusResult> Mine(CancellationToken ct) => CampusResult.Found(await ApplicationsForCurrentStudent()
        .OrderByDescending(x => x.CreatedAt).Select(ProjectApplicationDto()).ToListAsync(ct));

    public async Task<CampusResult> GetApplications(
        Guid? projectId,
        CampusRegistrationApplicationStatus? status,
        int? page,
        int? pageSize,
        CancellationToken ct = default)
    {
        var source = Applications(projectId, status);
        var ordered = source
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id);
        if (!page.HasValue && !pageSize.HasValue)
            return CampusResult.Found(await ordered.Select(ProjectApplicationDto()).ToListAsync(ct));

        var normalizedPage = Math.Max(1, page ?? 1);
        var normalizedPageSize = Math.Clamp(pageSize ?? 20, 1, 100);

        var total = await source.CountAsync(ct);
        var items = await ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(ProjectApplicationDto())
            .ToListAsync(ct);
        return CampusResult.Found(new PagedResult<object>(items, total, normalizedPage, normalizedPageSize));
    }

    private IQueryable<CampusRegistrationApplication> Applications(Guid? projectId, CampusRegistrationApplicationStatus? status)
    {
        var source = ScopedApplications().AsNoTracking();
        if (projectId.HasValue) source = source.Where(x => x.ProjectId == projectId);
        if (status.HasValue) source = source.Where(x => x.Status == status);
        return source;
    }

    public async Task<List<IReadOnlyList<object?>>> ExportAsync(Guid? projectId, CampusRegistrationApplicationStatus? status, CancellationToken ct)
    {
        var source = Applications(projectId, status);
        var rows = await source.OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Project!.Code, ProjectName = x.Project.Name, x.Student!.StudentNumber, StudentName = x.Student.Name, Status = x.Status, x.CreatedAt, Amount = x.PaymentOrder == null ? 0m : x.PaymentOrder.Amount, PaymentStatus = x.PaymentOrder == null ? (CampusPaymentOrderStatus?)null : x.PaymentOrder.Status, x.ReviewComment }).ToListAsync(ct);
        return rows.Select(x => (IReadOnlyList<object?>)[x.Code, x.ProjectName, x.StudentNumber, x.StudentName, SharedResourceText.Get("Exports.Campus.Application." + x.Status), x.CreatedAt, x.Amount, SharedResourceText.Get("Exports.Campus.Payment." + (x.PaymentStatus?.ToString() ?? "None")), x.ReviewComment]).ToList();
    }

    private IQueryable<CampusRegistrationProject> ScopedProjects() => current.RestrictedCollegeId is { } collegeId ? db.CampusRegistrationProjects.Where(x => x.CollegeId == null || x.CollegeId == collegeId) : db.CampusRegistrationProjects;
    private IQueryable<CampusRegistrationApplication> ScopedApplications() => current.RestrictedCollegeId is { } collegeId ? db.CampusRegistrationApplications.Where(x => x.Project!.CollegeId == null || x.Project.CollegeId == collegeId) : db.CampusRegistrationApplications;
    private IQueryable<CampusRegistrationApplication> ApplicationsForCurrentStudent() => db.CampusRegistrationApplications.Where(x => x.Student!.UserId == current.UserId);

    private static System.Linq.Expressions.Expression<Func<CampusRegistrationApplication, object>> ProjectApplicationDto() => x => new { x.Id, x.ProjectId, ProjectCode = x.Project!.Code, ProjectName = x.Project.Name, x.Status, x.ApplicantNote, x.CreatedAt, x.ReviewComment, x.ConfirmedAt, x.CancelledAt, StudentId = x.StudentId, StudentNumber = x.Student!.StudentNumber, StudentName = x.Student.Name, Order = x.PaymentOrder == null ? null : new { x.PaymentOrder.Id, x.PaymentOrder.OrderNumber, x.PaymentOrder.Amount, x.PaymentOrder.PaymentMethod, x.PaymentOrder.Status, x.PaymentOrder.ReferenceNumber } };
}

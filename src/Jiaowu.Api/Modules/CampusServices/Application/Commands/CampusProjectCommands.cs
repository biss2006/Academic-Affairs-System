using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class CampusProjectCommands(AppDbContext db, CurrentUserScope current)
{
    private readonly CampusRegistrationAccess access = new(db, current);
    private bool CanManageProject(CampusRegistrationProject project) => access.CanManageCollege(project.CollegeId);

    public async Task<CampusResult> CreateProject(ProjectRequest request, CancellationToken ct)
    {
        var error = ValidateProject(request);
        if (error is not null) return CampusResult.Invalid(new { message = error });
        if (!access.CanManageCollege(request.CollegeId)) return CampusResult.Forbidden();
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.CampusRegistrationProjects.AnyAsync(x => x.Code == code, ct)) return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.CodeExists") });
        var project = new CampusRegistrationProject
        {
            Code = code, Name = request.Name.Trim(), Description = TrimOrNull(request.Description), CollegeId = request.CollegeId,
            RegistrationStartsAt = request.RegistrationStartsAt, RegistrationEndsAt = request.RegistrationEndsAt,
            Capacity = request.Capacity, FeeAmount = request.FeeAmount, RequiresReview = request.RequiresReview,
            Status = request.Status, ContactName = TrimOrNull(request.ContactName), ContactPhone = TrimOrNull(request.ContactPhone),
            Notes = TrimOrNull(request.Notes), CreatedByUserId = current.UserId
        };
        db.CampusRegistrationProjects.Add(project);
        await db.SaveChangesAsync(ct);
        return CampusResult.Found(project.Id);
    }

    public async Task<CampusResult> UpdateProject(Guid id, ProjectRequest request, CancellationToken ct)
    {
        var project = await db.CampusRegistrationProjects.FindAsync([id], ct);
        if (project is null) return CampusResult.Missing();
        if (!CanManageProject(project)) return CampusResult.Forbidden();
        var error = ValidateProject(request);
        if (error is not null) return CampusResult.Invalid(new { message = error });
        if (!access.CanManageCollege(request.CollegeId)) return CampusResult.Forbidden();
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.CampusRegistrationProjects.AnyAsync(x => x.Id != id && x.Code == code, ct)) return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.CodeExists") });
        project.Code = code; project.Name = request.Name.Trim(); project.Description = TrimOrNull(request.Description); project.CollegeId = request.CollegeId;
        project.RegistrationStartsAt = request.RegistrationStartsAt; project.RegistrationEndsAt = request.RegistrationEndsAt; project.Capacity = request.Capacity;
        project.FeeAmount = request.FeeAmount; project.RequiresReview = request.RequiresReview; project.Status = request.Status;
        project.ContactName = TrimOrNull(request.ContactName); project.ContactPhone = TrimOrNull(request.ContactPhone); project.Notes = TrimOrNull(request.Notes);
        await db.SaveChangesAsync(ct);
        return CampusResult.Saved();
    }

    private static string? ValidateProject(ProjectRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Code) || r.Code.Trim().Length > 40)
            return SharedResourceText.Get("CampusRegistrations.Validation.Code");
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 120)
            return SharedResourceText.Get("CampusRegistrations.Validation.Name");
        if (r.RegistrationEndsAt <= r.RegistrationStartsAt)
            return SharedResourceText.Get("CampusRegistrations.Validation.Window");
        if (r.Capacity < 1) return SharedResourceText.Get("CampusRegistrations.Validation.Capacity");
        if (r.FeeAmount < 0) return SharedResourceText.Get("CampusRegistrations.Validation.Fee");
        return null;
    }

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

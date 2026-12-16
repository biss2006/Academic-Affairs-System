using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed record CampusApplicationResult(
    ApprovalCommandStatus Status, string? Detail = null, Guid? Id = null, CampusRegistrationApplicationStatus? ApplicationStatus = null);

internal sealed class CampusRegistrationCommand(AppDbContext db, CurrentUserScope current)
{
    private readonly CampusRegistrationAccess access = new(db, current);

    public Task<CampusApplicationResult> ApplyAsync(Guid projectId, string? note, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var student = await db.Students.Where(x => x.UserId == current.UserId)
                .Select(x => new { x.Id, x.AdministrativeClass!.Major!.CollegeId })
                .SingleOrDefaultAsync(ct);
            if (student is null)
                return new CampusApplicationResult(ApprovalCommandStatus.Invalid, SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

            var project = await db.CampusRegistrationProjects.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == projectId && (x.CollegeId == null || x.CollegeId == student.CollegeId), ct);
            if (project is null) return new CampusApplicationResult(ApprovalCommandStatus.Missing);
            var now = DateTime.UtcNow;
            if (project.Status != CampusRegistrationProjectStatus.Published ||
                now < project.RegistrationStartsAt || now > project.RegistrationEndsAt)
                return new CampusApplicationResult(ApprovalCommandStatus.Conflict,
                    SharedResourceText.Get("CampusRegistrations.Messages.RegistrationClosed"));
            if (await db.CampusRegistrationApplications.AnyAsync(x => x.ProjectId == projectId && x.StudentId == student.Id, ct))
                return new CampusApplicationResult(ApprovalCommandStatus.Conflict,
                    SharedResourceText.Get("CampusRegistrations.Messages.DuplicateRegistration"));

            var atCapacity = await access.ConfirmedCountAsync(projectId, ct) >= project.Capacity;
            var application = new CampusRegistrationApplication
            {
                ProjectId = projectId,
                StudentId = student.Id,
                ApplicantNote = Normalize(note),
                Status = atCapacity ? CampusRegistrationApplicationStatus.Waitlisted
                    : project.RequiresReview ? CampusRegistrationApplicationStatus.PendingReview
                    : CampusRegistrationApplicationStatus.PendingPayment
            };
            db.CampusRegistrationApplications.Add(application);
            if (application.Status == CampusRegistrationApplicationStatus.PendingPayment)
                CreateOrder(application, project);
            return new CampusApplicationResult(ApprovalCommandStatus.Created, Id: application.Id, ApplicationStatus: application.Status);
        }, result => result.Status == ApprovalCommandStatus.Created, ct);

    public async Task<ApprovalCommandResult> ReviewAsync(Guid id, bool approved, string? comment, CancellationToken ct)
    {
        try
        {
            return await ApprovalCommandTransaction.ExecuteAsync(db, async () =>
            {
                var application = await db.CampusRegistrationApplications.Include(x => x.Project)
                    .SingleOrDefaultAsync(x => x.Id == id, ct);
                if (application is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
                var project = application.Project!;
                if (!access.CanManageCollege(project.CollegeId)) return new ApprovalCommandResult(ApprovalCommandStatus.Forbidden);
                if (application.Status != CampusRegistrationApplicationStatus.PendingReview)
                    return ApprovalCommandResult.Conflict(SharedResourceText.Get("CampusRegistrations.Messages.ReviewNotNeeded"));

                var atCapacity = approved && await access.ConfirmedCountAsync(project.Id, ct) >= project.Capacity;
                new ApprovalReviewWriter(db, current.UserId).Record(application, approved, Normalize(comment), atCapacity);
                if (application.Status == CampusRegistrationApplicationStatus.PendingPayment)
                    CreateOrder(application, project);
                return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApprovalCommandResult.Conflict(SharedResourceText.Get("CampusRegistrations.Messages.RegistrationAlreadyHandled"));
        }
    }

    private void CreateOrder(CampusRegistrationApplication application, CampusRegistrationProject project)
    {
        var now = DateTime.UtcNow;
        var free = project.FeeAmount == 0;
        var order = new CampusPaymentOrder
        {
            ApplicationId = application.Id,
            OrderNumber = $"CR{now:yyyyMMddHHmmss}{Guid.NewGuid():N}"[..38],
            Amount = project.FeeAmount,
            PaymentMethod = free ? CampusPaymentMethod.Free : CampusPaymentMethod.Offline,
            Status = free ? CampusPaymentOrderStatus.Paid : CampusPaymentOrderStatus.Pending,
            ConfirmedAt = free ? now : null,
            ConfirmedByUserId = free ? current.UserId : null
        };
        db.CampusPaymentOrders.Add(order);
        if (free)
        {
            application.Status = CampusRegistrationApplicationStatus.Confirmed;
            application.ConfirmedAt = now;
        }
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

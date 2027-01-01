using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Identity.Contracts;

namespace Jiaowu.Api.Modules.Identity.Application.Commands;

internal abstract record ActivationResult
{
    internal sealed record Activated(string UserName) : ActivationResult;
    internal sealed record Invalid(string Detail) : ActivationResult;
    internal sealed record Conflict(string Detail) : ActivationResult;
    internal sealed record Rejected(IdentityResult Result) : ActivationResult;
}

internal sealed class StudentActivationCommand(
    AppDbContext db, UserManager<ApplicationUser> userManager, StudentActivationTicketService activationTickets)
{
    public async Task<ActivationResult> ActivateAsync(StudentActivationRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var studentNumber = request.StudentNumber.Trim();
        var executionStrategy = db.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync<ActivationResult>(async () =>
        {
            var student = await db.Students
                .Include(x => x.AdministrativeClass)
                .ThenInclude(x => x!.Major)
                .FirstOrDefaultAsync(x =>
                        x.Status == StudentStatus.Active && !x.IsArchived &&
                        x.Name == name &&
                        x.StudentNumber == studentNumber &&
                        x.EnrollmentYear == request.Grade &&
                        x.AdministrativeClassId == request.AdministrativeClassId &&
                        x.AdministrativeClass!.Grade == request.Grade &&
                        x.AdministrativeClass.MajorId == request.MajorId &&
                        x.AdministrativeClass.Major!.CollegeId == request.CollegeId,
                    cancellationToken);
            if (student is null)
                return new ActivationResult.Invalid(SharedResourceText.Get("Auth.Activation.RecordMismatch"));
            if (!activationTickets.Matches(request.ActivationTicket, student.Id, student.UpdatedAt.Ticks))
                return new ActivationResult.Invalid(SharedResourceText.Get("Auth.Activation.TicketInvalid"));
            if (student.UserId.HasValue)
                return new ActivationResult.Conflict(SharedResourceText.Get("Auth.Activation.AlreadyActive"));
            if (await userManager.FindByNameAsync(studentNumber) is not null)
                return new ActivationResult.Conflict(SharedResourceText.Get("Auth.Activation.AccountNotLinked"));

            await using var transaction =
                await db.Database.BeginTransactionAsync(cancellationToken);
            var user = new ApplicationUser
            {
                UserName = studentNumber,
                DisplayName = student.Name,
                StaffNumber = studentNumber,
                CollegeId = request.CollegeId,
                IsEnabled = true,
                LockoutEnabled = true
            };
            var result = await userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new ActivationResult.Rejected(result);
            }
            result = await userManager.AddToRoleAsync(user, SystemRoles.Student);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new ActivationResult.Rejected(result);
            }

            student.UserId = user.Id;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ActivationResult.Activated(studentNumber);
        });
    }
}

using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed partial class PersonnelCommands(AppDbContext db,
    ICurrentUserDataScope currentUserDataScope, UserManager<ApplicationUser> userManager, IAppCache cache)
{
    internal async Task<PeopleResult> CreateTeacher(
        TeacherRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateCollegeAsync(request.CollegeId, cancellationToken);
        if (validation is not null) return validation;

        var entity = new Teacher
        {
            TeacherNumber = request.TeacherNumber.Trim(),
            Name = request.Name.Trim(),
            Gender = request.Gender,
            CollegeId = request.CollegeId,
            Title = Normalize(request.Title),
            Status = request.Status,
            HireDate = request.HireDate,
            IsExternal = request.IsExternal,
            Phone = Normalize(request.Phone),
            Email = Normalize(request.Email),
            Notes = Normalize(request.Notes)
        };
        db.Teachers.Add(entity);
        return await SaveCreatedAsync(entity.Id, cancellationToken);
    }

    internal async Task<PeopleResult> UpdateTeacher(
        Guid id,
        TeacherRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Teachers.FindAsync([id], cancellationToken);
        if (entity is null) return PeopleResult.Missing();
        if (!CanAccessCollege(entity.CollegeId)) return PeopleResult.Forbidden();
        var validation = await ValidateCollegeAsync(request.CollegeId, cancellationToken);
        if (validation is not null) return validation;

        if (entity.IsArchived) return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.RestoreArchivedBeforeEditing"));
        entity.TeacherNumber = request.TeacherNumber.Trim();
        entity.Name = request.Name.Trim();
        entity.Gender = request.Gender;
        entity.CollegeId = request.CollegeId;
        entity.Title = Normalize(request.Title);
        entity.Status = request.Status;
        entity.HireDate = request.HireDate;
        entity.IsExternal = request.IsExternal;
        entity.Phone = Normalize(request.Phone);
        entity.Email = Normalize(request.Email);
        entity.Notes = Normalize(request.Notes);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<PeopleResult> DeleteTeacher(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.Teachers.FindAsync([id], cancellationToken);
        if (entity is null) return PeopleResult.Missing();
        if (!CanAccessCollege(entity.CollegeId)) return PeopleResult.Forbidden();
        if (entity.UserId.HasValue)
        {
            return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.TeacherAccountLinked"));
        }

        if (entity.IsArchived) return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.ArchivedCannotDelete"));
        db.Teachers.Remove(entity);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<PeopleResult> ActivateTeacherAccount(
        Guid id,
        TeacherAccountActivationRequest request,
        CancellationToken cancellationToken)
    {
        return await db.ExecuteInRetriableTransactionAsync<PeopleResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var teacher = await db.Teachers.FindAsync([id], cancellationToken);
                if (teacher is null) return PeopleResult.Missing();
                if (!CanAccessCollege(teacher.CollegeId)) return PeopleResult.Forbidden();
                if (teacher.IsArchived || teacher.Status != TeacherStatus.Active)
                {
                    return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.ActiveTeacherRequired"));
                }
                if (teacher.UserId.HasValue)
                {
                    return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.TeacherAlreadyLinked"));
                }

                var userName = teacher.TeacherNumber.Trim();
                if (await userManager.FindByNameAsync(userName) is not null)
                {
                    return PeopleResult.Conflict(
                        SharedResourceText.Get("Personnel.Messages.TeacherAccountLinkMismatch"));
                }

                var user = new ApplicationUser
                {
                    UserName = userName,
                    DisplayName = teacher.Name,
                    StaffNumber = userName,
                    CollegeId = teacher.CollegeId,
                    IsEnabled = true,
                    LockoutEnabled = true
                };
                var result = await userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return PeopleResult.Identity(result);
                }

                result = await userManager.AddToRoleAsync(
                    user,
                    SystemRoles.Teacher);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return PeopleResult.Identity(result);
                }

                teacher.UserId = user.Id;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                await cache.RemoveByTagAsync(
                    AppCacheTags.Timetables,
                    cancellationToken);
                return PeopleResult.Found(new { user.Id, UserName = userName });
            },
            cancellationToken);
    }

    private bool CanAccessCollege(Guid collegeId) =>
        currentUserDataScope.Current.CanAccessCollege(collegeId);

    private async Task<PeopleResult?> ValidateCollegeAsync(
        Guid collegeId,
        CancellationToken cancellationToken)
    {
        if (!CanAccessCollege(collegeId)) return PeopleResult.Forbidden();
        if (!await db.Colleges.AnyAsync(x => x.Id == collegeId, cancellationToken))
            return PeopleResult.Invalid(SharedResourceText.Get("BaseData.College.NotFound"));
        return null;
    }

    private async Task<PeopleResult> SaveCreatedAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await cache.RemoveByTagAsync(
                AppCacheTags.Timetables,
                cancellationToken);
            await cache.RemoveByTagAsync(
                AppCacheTags.Analytics,
                cancellationToken);
            return PeopleResult.Created(id);
        }
        catch (DbUpdateException)
        {
            return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.DuplicateCodeOrInvalidReference"));
        }
    }

    private async Task<PeopleResult> SaveNoContentAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await cache.RemoveByTagAsync(
                AppCacheTags.Timetables,
                cancellationToken);
            await cache.RemoveByTagAsync(
                AppCacheTags.Analytics,
                cancellationToken);
            return PeopleResult.Saved();
        }
        catch (DbUpdateException)
        {
            return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.DuplicateCodeOrReferenced"));
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

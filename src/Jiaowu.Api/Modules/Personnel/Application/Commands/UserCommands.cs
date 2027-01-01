using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Jiaowu.Api.Infrastructure.Caching;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed partial class UserCommands(AppDbContext db, UserManager<ApplicationUser> userManager,
    IAppCache cache, string? currentUserId)
{
    internal async Task<PeopleResult> Create(
        CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var roles = request.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = ValidateRoles(roles);
        if (invalidRoles is not null) return invalidRoles;
        var staffNumber = Normalize(request.StaffNumber);
        var counselorClasses = await ResolveCounselorClassesAsync(
            roles,
            request.CollegeId,
            request.CounselorClassIds,
            null,
            cancellationToken);
        if (counselorClasses.Error is not null) return counselorClasses.Error;
        return await db.ExecuteInRetriableTransactionAsync<PeopleResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var profiles = await ResolveProfilesAsync(staffNumber, roles);
                if (profiles.Error is not null) return profiles.Error;

                var user = new ApplicationUser
                {
                    UserName = request.UserName.Trim(),
                    DisplayName = request.DisplayName.Trim(),
                    StaffNumber = staffNumber,
                    CollegeId = request.CollegeId,
                    LockoutEnabled = true,
                    IsEnabled = true
                };
                var result = await userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                    return PeopleResult.Identity(result);

                result = await userManager.AddToRolesAsync(user, roles);
                if (!result.Succeeded)
                    return PeopleResult.Identity(result);

                if (profiles.Teacher is not null)
                    profiles.Teacher.UserId = user.Id;
                if (profiles.Student is not null)
                    profiles.Student.UserId = user.Id;
                ApplyCounselorAssignments(
                    user,
                    roles,
                    request.CounselorClassIds,
                    counselorClasses.Classes,
                    []);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                await cache.RemoveByTagAsync(AppCacheTags.BaseData, cancellationToken);
                return PeopleResult.Created(user.Id);
            },
            cancellationToken);
    }

    internal async Task<PeopleResult> SetStatus(Guid id, SetUserStatusRequest request)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return PeopleResult.Missing();
        if (currentUserId == id.ToString() &&
            !request.IsEnabled)
            return PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.CannotDisableCurrentAccount"));

        user.IsEnabled = request.IsEnabled;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded) return PeopleResult.Identity(result);
        result = await userManager.UpdateSecurityStampAsync(user);
        return result.Succeeded ? PeopleResult.Saved() : PeopleResult.Identity(result);
    }

    internal async Task<PeopleResult> SetRoles(
        Guid id,
        SetRolesRequest request,
        CancellationToken cancellationToken)
    {
        var roles = request.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = ValidateRoles(roles);
        if (invalidRoles is not null) return invalidRoles;
        var staffNumber = Normalize(request.StaffNumber);
        var counselorClasses = await ResolveCounselorClassesAsync(
            roles,
            request.CollegeId,
            request.CounselorClassIds,
            id,
            cancellationToken);
        if (counselorClasses.Error is not null) return counselorClasses.Error;
        return await db.ExecuteInRetriableTransactionAsync<PeopleResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var user = await userManager.FindByIdAsync(id.ToString());
                if (user is null) return PeopleResult.Missing();
                var profiles = await ResolveProfilesAsync(
                    staffNumber,
                    roles,
                    user.Id);
                if (profiles.Error is not null) return profiles.Error;

                var existing = await userManager.GetRolesAsync(user);
                if (currentUserId == id.ToString() &&
                    existing.Contains(SystemRoles.SuperAdmin) &&
                    !roles.Contains(
                        SystemRoles.SuperAdmin,
                        StringComparer.OrdinalIgnoreCase))
                {
                    return PeopleResult.Invalid(
                        SharedResourceText.Get("Users.Messages.CannotRemoveCurrentSuperAdminRole"));
                }

                user.StaffNumber = staffNumber;
                user.CollegeId = request.CollegeId;
                var updateResult = await userManager.UpdateAsync(user);
                if (!updateResult.Succeeded)
                    return PeopleResult.Identity(updateResult);
                var removeResult = await userManager.RemoveFromRolesAsync(
                    user,
                    existing.Except(roles, StringComparer.OrdinalIgnoreCase));
                if (!removeResult.Succeeded)
                    return PeopleResult.Identity(removeResult);
                var addResult = await userManager.AddToRolesAsync(
                    user,
                    roles.Except(existing, StringComparer.OrdinalIgnoreCase));
                if (!addResult.Succeeded)
                    return PeopleResult.Identity(addResult);

                var linkedTeachers = await db.Teachers
                    .Where(x => x.UserId == id)
                    .ToListAsync();
                var linkedStudents = await db.Students
                    .Where(x => x.UserId == id)
                    .ToListAsync();
                var linkedClasses = await db.AdministrativeClasses
                    .Where(x => x.CounselorUserId == id)
                    .ToListAsync(cancellationToken);
                if (!roles.Contains(
                        SystemRoles.Teacher,
                        StringComparer.OrdinalIgnoreCase))
                    foreach (var teacher in linkedTeachers)
                        teacher.UserId = null;
                if (!roles.Contains(
                        SystemRoles.Student,
                        StringComparer.OrdinalIgnoreCase))
                    foreach (var student in linkedStudents)
                        student.UserId = null;
                if (profiles.Teacher is not null)
                    profiles.Teacher.UserId = id;
                if (profiles.Student is not null)
                    profiles.Student.UserId = id;
                ApplyCounselorAssignments(
                    user,
                    roles,
                    request.CounselorClassIds,
                    counselorClasses.Classes,
                    linkedClasses);
                await db.SaveChangesAsync(cancellationToken);
                var stampResult = await userManager.UpdateSecurityStampAsync(user);
                if (!stampResult.Succeeded)
                    return PeopleResult.Identity(stampResult);
                await transaction.CommitAsync(cancellationToken);
                await cache.RemoveByTagAsync(AppCacheTags.BaseData, cancellationToken);
                return PeopleResult.Saved();
            },
            cancellationToken);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static async Task<PeopleResult> ResetPassword(UserManager<ApplicationUser> userManager, Guid id, ResetUserPasswordRequest request)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return PeopleResult.Missing();
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, request.NewPassword);
        return result.Succeeded ? PeopleResult.Saved() : PeopleResult.Identity(result);
    }
}

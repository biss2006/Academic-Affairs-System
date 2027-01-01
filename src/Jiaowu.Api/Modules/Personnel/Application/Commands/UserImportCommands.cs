using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Jiaowu.Api.Infrastructure.Excel;
using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed record UserImportOutcome(ExcelImportResult? Result = null,
    IReadOnlyList<string>? Errors = null, IdentityResult? IdentityError = null, int? RowNumber = null)
{
    internal static UserImportOutcome Failed(IdentityResult result, int rowNumber) =>
        new(IdentityError: result, RowNumber: rowNumber);
}

internal sealed partial class UserImportCommands(AppDbContext db, UserManager<ApplicationUser> userManager)
{
    internal async Task<UserImportOutcome> ImportAsync(
        IReadOnlyList<ExcelRow> rows, string? currentUserId, bool validateOnly, CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteAsync(rows, currentUserId, validateOnly, cancellationToken);
        }
        finally
        {
            // Identity persists intermediate steps. Discard tracked objects after rollback or preview.
            db.ChangeTracker.Clear();
        }
    }

    private Task<UserImportOutcome> ExecuteAsync(
        IReadOnlyList<ExcelRow> rows, string? currentUserId, bool validateOnly, CancellationToken cancellationToken) =>
        db.ExecuteInRetriableTransactionAsync<UserImportOutcome>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var colleges = await db.Colleges.AsNoTracking().ToDictionaryAsync(
                    x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
                var users = await userManager.Users.ToDictionaryAsync(
                    x => x.UserName!, StringComparer.OrdinalIgnoreCase, cancellationToken);
                var teachers = await db.Teachers.ToDictionaryAsync(
                    x => x.TeacherNumber,
                    StringComparer.OrdinalIgnoreCase,
                    cancellationToken);
                var students = await db.Students.ToDictionaryAsync(
                    x => x.StudentNumber,
                    StringComparer.OrdinalIgnoreCase,
                    cancellationToken);
                var errors = new List<string>();
                var plans = new List<UserImportPlan>();
                var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var plannedTeachers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var plannedStudents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var row in rows)
                {
                    var userName = Required(row, "登录账号", errors);
                    var displayName = Required(row, "姓名", errors);
                    if (userName is null || displayName is null) continue;
                    if (!seenNames.Add(userName))
                    {
                        errors.Add(SharedResourceText.Get("Users.Import.DuplicateUsername", row.RowNumber, userName));
                        continue;
                    }

                    var existing = users.GetValueOrDefault(userName);
                    var password = Optional(row, "初始密码");
                    if (existing is null && (password?.Length ?? 0) < 8)
                        errors.Add(SharedResourceText.Get("Users.Import.InitialPasswordTooShort", row.RowNumber));
                    if (password is { Length: > 0 and < 8 })
                        errors.Add(SharedResourceText.Get("Users.Import.PasswordTooShort", row.RowNumber));

                    var roleNames = ParseRoles(row, errors);
                    var enabled = ParseEnabled(row, errors);
                    var staffNumber = Optional(row, "工号/学号");
                    Guid? collegeId = null;
                    var collegeCode = Optional(row, "学院编码");
                    if (collegeCode is not null)
                    {
                        if (!colleges.TryGetValue(collegeCode, out var college))
                            errors.Add(
                                SharedResourceText.Get("ExcelImport.Row.CollegeCodeNotFound", row.RowNumber, collegeCode));
                        else collegeId = college.Id;
                    }

                    Teacher? teacher = null;
                    Student? student = null;
                    if (roleNames.Contains(
                            SystemRoles.Teacher,
                            StringComparer.OrdinalIgnoreCase))
                    {
                        if (staffNumber is null ||
                            !teachers.TryGetValue(staffNumber, out teacher))
                            errors.Add(SharedResourceText.Get("Users.Import.EmployeeNumberRequired", row.RowNumber));
                        else if (teacher.UserId.HasValue &&
                                 teacher.UserId != existing?.Id)
                            errors.Add(
                                SharedResourceText.Get("Users.Import.EmployeeNumberLinked", row.RowNumber, staffNumber));
                        else if (!plannedTeachers.Add(staffNumber))
                            errors.Add(
                                SharedResourceText.Get("Users.Import.EmployeeNumberRepeated", row.RowNumber, staffNumber));
                    }
                    if (roleNames.Contains(
                            SystemRoles.Student,
                            StringComparer.OrdinalIgnoreCase))
                    {
                        if (staffNumber is null ||
                            !students.TryGetValue(staffNumber, out student))
                            errors.Add(SharedResourceText.Get("Users.Import.StudentNumberRequired", row.RowNumber));
                        else if (student.UserId.HasValue &&
                                 student.UserId != existing?.Id)
                            errors.Add(
                                SharedResourceText.Get("Users.Import.StudentNumberLinked", row.RowNumber, staffNumber));
                        else if (!plannedStudents.Add(staffNumber))
                            errors.Add(
                                SharedResourceText.Get("Users.Import.StudentNumberRepeated", row.RowNumber, staffNumber));
                    }

                    if (existing?.Id.ToString() == currentUserId)
                    {
                        if (!enabled)
                            errors.Add(SharedResourceText.Get("Users.Import.CannotDisableCurrentAccount", row.RowNumber));
                        if (!roleNames.Contains(
                                SystemRoles.SuperAdmin,
                                StringComparer.OrdinalIgnoreCase))
                            errors.Add(
                                SharedResourceText.Get("Users.Import.CannotRemoveOwnSuperAdmin", row.RowNumber));
                    }

                    plans.Add(new UserImportPlan(
                        row.RowNumber, existing, userName, displayName, password,
                        staffNumber, collegeId, roleNames, enabled, teacher, student));
                }

                if (errors.Count > 0) return new UserImportOutcome(Errors: errors);

                var created = 0;
                var updated = 0;
                foreach (var plan in plans)
                {
                    var user = plan.Existing;
                    if (user is null)
                    {
                        user = new ApplicationUser
                        {
                            UserName = plan.UserName,
                            DisplayName = plan.DisplayName,
                            StaffNumber = plan.StaffNumber,
                            CollegeId = plan.CollegeId,
                            IsEnabled = plan.IsEnabled,
                            LockoutEnabled = true
                        };
                        var createResult = await userManager.CreateAsync(
                            user,
                            plan.Password!);
                        if (!createResult.Succeeded)
                        {
                            await transaction.RollbackAsync(cancellationToken);
                            return UserImportOutcome.Failed(
                                createResult,
                                plan.RowNumber);
                        }
                        created++;
                    }
                    else
                    {
                        user.DisplayName = plan.DisplayName;
                        user.StaffNumber = plan.StaffNumber;
                        user.CollegeId = plan.CollegeId;
                        user.IsEnabled = plan.IsEnabled;
                        var updateResult = await userManager.UpdateAsync(user);
                        if (!updateResult.Succeeded)
                        {
                            await transaction.RollbackAsync(cancellationToken);
                            return UserImportOutcome.Failed(
                                updateResult,
                                plan.RowNumber);
                        }
                        if (plan.Password is not null)
                        {
                            var token = await userManager
                                .GeneratePasswordResetTokenAsync(user);
                            var passwordResult = await userManager.ResetPasswordAsync(
                                user,
                                token,
                                plan.Password);
                            if (!passwordResult.Succeeded)
                            {
                                await transaction.RollbackAsync(cancellationToken);
                                return UserImportOutcome.Failed(
                                    passwordResult,
                                    plan.RowNumber);
                            }
                        }
                        updated++;
                    }

                    var existingRoles = await userManager.GetRolesAsync(user);
                    var removeResult = await userManager.RemoveFromRolesAsync(
                        user,
                        existingRoles.Except(
                            plan.Roles,
                            StringComparer.OrdinalIgnoreCase));
                    if (!removeResult.Succeeded)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return UserImportOutcome.Failed(removeResult, plan.RowNumber);
                    }
                    var addResult = await userManager.AddToRolesAsync(
                        user,
                        plan.Roles.Except(
                            existingRoles,
                            StringComparer.OrdinalIgnoreCase));
                    if (!addResult.Succeeded)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return UserImportOutcome.Failed(addResult, plan.RowNumber);
                    }

                    if (plan.Existing is not null)
                    {
                        var stampResult = await userManager.UpdateSecurityStampAsync(user);
                        if (!stampResult.Succeeded)
                        {
                            await transaction.RollbackAsync(cancellationToken);
                            return UserImportOutcome.Failed(stampResult, plan.RowNumber);
                        }
                    }

                    foreach (var linked in await db.Teachers
                                 .Where(x => x.UserId == user.Id)
                                 .ToListAsync(cancellationToken))
                        if (linked != plan.Teacher) linked.UserId = null;
                    foreach (var linked in await db.Students
                                 .Where(x => x.UserId == user.Id)
                                 .ToListAsync(cancellationToken))
                        if (linked != plan.Student) linked.UserId = null;
                    if (plan.Teacher is not null) plan.Teacher.UserId = user.Id;
                    if (plan.Student is not null) plan.Student.UserId = user.Id;
                    await db.SaveChangesAsync(cancellationToken);
                }

                var result = new ExcelImportResult(created, updated, plans.Count);
                if (validateOnly)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return new UserImportOutcome(result with { Preview = true });
                }
                await transaction.CommitAsync(cancellationToken);
                return new UserImportOutcome(result);
            },
            cancellationToken);
}

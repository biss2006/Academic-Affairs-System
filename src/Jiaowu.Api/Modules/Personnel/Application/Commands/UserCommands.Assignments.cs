using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed partial class UserCommands
{
    private PeopleResult? ValidateRoles(IReadOnlyCollection<string> roles)
    {
        if (roles.Count == 0) return PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.RoleRequired"));
        var invalidRoles = roles
            .Except(SystemRoles.All, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return invalidRoles.Length == 0
            ? null
            : PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.InvalidRoles", string.Join(", ", invalidRoles)));
    }

    private async Task<(Teacher? Teacher, Student? Student, PeopleResult? Error)>
        ResolveProfilesAsync(
            string? staffNumber,
            IReadOnlyCollection<string> roles,
            Guid? currentUserId = null)
    {
        var needsTeacher = roles.Contains(
            SystemRoles.Teacher,
            StringComparer.OrdinalIgnoreCase);
        var needsStudent = roles.Contains(
            SystemRoles.Student,
            StringComparer.OrdinalIgnoreCase);
        if (!needsTeacher && !needsStudent) return (null, null, null);
        if (string.IsNullOrWhiteSpace(staffNumber))
            return (null, null, PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.TeacherOrStudentNumberRequired")));

        Teacher? teacher = null;
        Student? student = null;
        if (needsTeacher)
        {
            teacher = await db.Teachers.SingleOrDefaultAsync(
                x => x.TeacherNumber == staffNumber);
            if (teacher is null)
                return (null, null, PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.TeacherRecordNotFound")));
            if (teacher.UserId.HasValue && teacher.UserId != currentUserId)
                return (null, null, PeopleResult.Conflict(SharedResourceText.Get("Users.Messages.TeacherLinkedElsewhere")));
        }
        if (needsStudent)
        {
            student = await db.Students.SingleOrDefaultAsync(
                x => x.StudentNumber == staffNumber);
            if (student is null)
                return (null, null, PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.StudentRecordNotFound")));
            if (student.UserId.HasValue && student.UserId != currentUserId)
                return (null, null, PeopleResult.Conflict(SharedResourceText.Get("Users.Messages.StudentLinkedElsewhere")));
        }

        return (teacher, student, null);
    }

    private async Task<(List<AdministrativeClass> Classes, PeopleResult? Error)>
        ResolveCounselorClassesAsync(
            IReadOnlyCollection<string> roles,
            Guid? collegeId,
            IReadOnlyCollection<Guid>? requestedClassIds,
            Guid? currentUserId,
            CancellationToken cancellationToken)
    {
        var hasCounselorRole = roles.Contains(
            SystemRoles.Counselor,
            StringComparer.OrdinalIgnoreCase);
        if (requestedClassIds is null && (!hasCounselorRole || !currentUserId.HasValue))
            return ([], null);

        var classIds = requestedClassIds is null
            ? await db.AdministrativeClasses.AsNoTracking()
                .Where(x => x.CounselorUserId == currentUserId)
                .Select(x => x.Id)
                .ToArrayAsync(cancellationToken)
            : requestedClassIds.Distinct().ToArray();
        if (!hasCounselorRole && classIds.Length > 0)
            return ([], PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.CounselorRequiredForClassScope")));
        if (classIds.Length == 0) return ([], null);

        var classes = await db.AdministrativeClasses
            .Include(x => x.Major)
            .Where(x => classIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (classes.Count != classIds.Length)
            return ([], PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.InvalidAdministrativeClasses")));
        if (collegeId.HasValue && classes.Any(x => x.Major!.CollegeId != collegeId.Value))
            return ([], PeopleResult.Invalid(SharedResourceText.Get("Users.Messages.CounselorClassesOutsideCollege")));

        var occupied = classes
            .Where(x => x.CounselorUserId.HasValue &&
                        x.CounselorUserId != currentUserId)
            .Select(x => x.Name)
            .OrderBy(x => x)
            .ToArray();
        if (occupied.Length > 0)
            return ([], PeopleResult.Conflict(
                SharedResourceText.Get("Users.Counselors.ClassesAlreadyAssigned", string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), occupied))));

        return (classes, null);
    }

    private static void ApplyCounselorAssignments(
        ApplicationUser user,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<Guid>? requestedClassIds,
        IReadOnlyCollection<AdministrativeClass> requestedClasses,
        IReadOnlyCollection<AdministrativeClass> currentlyLinkedClasses)
    {
        var hasCounselorRole = roles.Contains(
            SystemRoles.Counselor,
            StringComparer.OrdinalIgnoreCase);
        if (!hasCounselorRole)
        {
            foreach (var administrativeClass in currentlyLinkedClasses)
            {
                administrativeClass.CounselorUserId = null;
                administrativeClass.CounselorName = null;
            }
            return;
        }

        // A null value keeps existing assignments for backwards-compatible API clients.
        if (requestedClassIds is null) return;
        var selectedIds = requestedClassIds.ToHashSet();
        foreach (var administrativeClass in currentlyLinkedClasses
                     .Where(x => !selectedIds.Contains(x.Id)))
        {
            administrativeClass.CounselorUserId = null;
            administrativeClass.CounselorName = null;
        }
        foreach (var administrativeClass in requestedClasses)
        {
            administrativeClass.CounselorUserId = user.Id;
            administrativeClass.CounselorName = user.DisplayName;
        }
    }
}

using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Academic;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed partial class PersonnelQueries
{
    internal async Task<IReadOnlyList<IReadOnlyList<object?>>> ExportAsync(
        string kind, PersonnelQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<IReadOnlyList<object?>> rows;
        if (kind.Equals("teachers", StringComparison.OrdinalIgnoreCase))
        {
            var source = Teachers(query);
            rows = (await source.Include(x => x.College).OrderBy(x => x.TeacherNumber)
                    .ToListAsync(cancellationToken))
                .Select(x => Row(
                    x.TeacherNumber, x.Name, GenderName(x.Gender), x.College!.Code,
                    x.Title, TeacherStatusName(x.Status), x.HireDate,
                    x.IsExternal ? SharedResourceText.Get("Exports.Values.TeacherType.External") : SharedResourceText.Get("Exports.Values.TeacherType.Internal"), x.Phone, x.Email, x.Notes))
                .ToList();
        }
        else
        {
            var source = Students(query);
            rows = (await source.Include(x => x.AdministrativeClass)
                    .OrderBy(x => x.StudentNumber).ToListAsync(cancellationToken))
                .Select(x => Row(
                    x.StudentNumber, x.Name, GenderName(x.Gender),
                    x.AdministrativeClass!.Code, x.EnrollmentYear, x.EnrollmentDate,
                    StudentStatusName(x.Status), x.DateOfBirth, x.EnglishName,
                    x.IdCardNumber, x.Nationality, x.Ethnicity, x.PoliticalStatus,
                    x.NativePlace, x.HouseholdAddress, x.CurrentAddress, x.PostalCode,
                    x.Phone, x.Email, x.Qq, x.WeChat, x.EmergencyContactName,
                    x.EmergencyContactRelationship, x.EmergencyContactPhone,
                    x.SpecialTags, x.SpecialNeeds, x.Biography, x.Notes))
                .ToList();
        }

        return rows;
    }

    internal async Task<IReadOnlyList<IReadOnlyList<object?>>> CurrentCoursesAsync(
        PersonnelQuery query, Guid[]? studentIds, CancellationToken cancellationToken)
    {
        var source = Students(query);
        var selectedIds = studentIds?.Distinct().ToArray() ?? [];
        if (selectedIds.Length > 0)
            source = source.WhereIn(selectedIds, x => x.Id);

        var students = await source.OrderBy(x => x.StudentNumber)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                x.AdministrativeClassId,
                ClassName = x.AdministrativeClass!.Name,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeName = x.AdministrativeClass.Major.College!.Name
            })
            .ToListAsync(cancellationToken);
        var summaries = await StudentCurrentCourseQuery.GetAsync(
            db,
            students.Select(x => new CurrentCourseStudent(x.Id, x.AdministrativeClassId))
                .ToList(),
            cancellationToken);
        var rows = students.Select(student =>
        {
            var summary = summaries[student.Id];
            return Row(
                student.StudentNumber,
                student.Name,
                student.CollegeName,
                student.MajorName,
                student.ClassName,
                string.Join("；", summary.Courses.Select(course =>
                    $"{course.CourseCode} {course.CourseName}")),
                string.Join("；", summary.Courses.Select(course =>
                    $"{course.Credits:0.##}")),
                summary.TotalCredits);
        }).ToList();
        return rows;
    }

    private IQueryable<Teacher> Teachers(PersonnelQuery query)
    {
        var source = ApplyTeacherScope(db.Teachers.AsNoTracking());
        if (query.IsArchived.HasValue) source = source.Where(x => x.IsArchived == query.IsArchived.Value);
        if (query.CollegeId.HasValue)
            source = source.Where(x => x.CollegeId == query.CollegeId);
        if (query.TeacherStatus.HasValue)
            source = source.Where(x => x.Status == query.TeacherStatus);
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim();
            source = source.Where(x =>
                x.TeacherNumber.Contains(keyword) || x.Name.Contains(keyword) ||
                (x.Title != null && x.Title.Contains(keyword)));
        }
        return source;
    }

    private IQueryable<Student> Students(PersonnelQuery query)
    {
        var source = ApplyStudentScope(db.Students.AsNoTracking());
        if (query.IsArchived.HasValue) source = source.Where(x => x.IsArchived == query.IsArchived.Value);
        if (query.CollegeId.HasValue)
            source = source.Where(x =>
                x.AdministrativeClass!.Major!.CollegeId == query.CollegeId);
        if (query.MajorId.HasValue)
            source = source.Where(x => x.AdministrativeClass!.MajorId == query.MajorId);
        if (query.ClassId.HasValue)
            source = source.Where(x => x.AdministrativeClassId == query.ClassId);
        if (query.EnrollmentYear.HasValue)
            source = source.Where(x => x.EnrollmentYear == query.EnrollmentYear);
        if (query.StudentStatus.HasValue)
            source = source.Where(x => x.Status == query.StudentStatus);
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim();
            source = source.Where(x =>
                x.StudentNumber.Contains(keyword) || x.Name.Contains(keyword));
        }
        return source;
    }

    private static IReadOnlyList<object?> Row(params object?[] values) => values;

    private static string GenderName(Gender value) => value switch
    {
        Gender.Male => SharedResourceText.Get("Exports.Values.Male"),
        Gender.Female => SharedResourceText.Get("Exports.Values.Female"),
        _ => SharedResourceText.Get("Exports.Values.GenderNotSet")
    };
    private static string TeacherStatusName(TeacherStatus value) => value switch
    {
        TeacherStatus.Active => SharedResourceText.Get("Exports.Values.Employment.Active"),
        TeacherStatus.OnLeave => SharedResourceText.Get("Exports.Values.Employment.OnLeave"),
        TeacherStatus.Retired => SharedResourceText.Get("Exports.Values.Employment.Retired"),
        _ => SharedResourceText.Get("Exports.Values.Employment.Departed")
    };
    private static string StudentStatusName(StudentStatus value) => value switch
    {
        StudentStatus.Active => SharedResourceText.Get("Exports.Values.Enrollment.Active"),
        StudentStatus.Suspended => SharedResourceText.Get("Exports.Values.Enrollment.Suspended"),
        StudentStatus.Retained => SharedResourceText.Get("Exports.Values.Enrollment.Retained"),
        StudentStatus.Graduated => SharedResourceText.Get("Exports.Values.Enrollment.Graduated"),
        _ => SharedResourceText.Get("Exports.Values.Enrollment.Withdrawn")
    };
}

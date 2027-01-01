using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Infrastructure.Academic;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed partial class PersonnelQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<PagedResult<object>> GetTeachers(
        PersonnelQuery query,
        CancellationToken cancellationToken)
    {
        var page = NormalizePage(query.Page);
        var pageSize = NormalizePageSize(query.PageSize);
        var source = Teachers(query);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderBy(x => x.TeacherNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.TeacherNumber,
                x.Name,
                x.Gender,
                x.CollegeId,
                CollegeName = x.College!.Name,
                x.Title,
                x.Status,
                x.HireDate,
                x.IsExternal,
                x.Phone,
                x.Email,
                x.Notes,
                x.UserId,
                x.IsArchived, x.ArchivedAt, x.ArchiveReason, x.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<object>(items, total, page, pageSize);
    }

    internal async Task<PagedResult<object>> GetStudents(
        PersonnelQuery query,
        CancellationToken cancellationToken)
    {
        var roles = currentUserDataScope.Current.Roles;
        var canReadFullProfile = roles.Any(role =>
            role is SystemRoles.SuperAdmin or
                SystemRoles.AcademicAdmin or
                SystemRoles.CollegeAdmin or
                SystemRoles.Counselor);
        var page = NormalizePage(query.Page);
        var pageSize = NormalizePageSize(query.PageSize);
        var source = Students(query);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderBy(x => x.StudentNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                x.Gender,
                x.AdministrativeClassId,
                ClassName = x.AdministrativeClass!.Name,
                MajorId = x.AdministrativeClass.MajorId,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeId = x.AdministrativeClass.Major.CollegeId,
                CollegeName = x.AdministrativeClass.Major.College!.Name,
                x.EnrollmentYear,
                x.EnrollmentDate,
                x.Status,
                x.DateOfBirth,
                EnglishName = canReadFullProfile ? x.EnglishName : null,
                IdCardNumber = canReadFullProfile ? x.IdCardNumber : null,
                Nationality = canReadFullProfile ? x.Nationality : null,
                Ethnicity = canReadFullProfile ? x.Ethnicity : null,
                PoliticalStatus = canReadFullProfile ? x.PoliticalStatus : null,
                NativePlace = canReadFullProfile ? x.NativePlace : null,
                HouseholdAddress = canReadFullProfile ? x.HouseholdAddress : null,
                CurrentAddress = canReadFullProfile ? x.CurrentAddress : null,
                PostalCode = canReadFullProfile ? x.PostalCode : null,
                x.Phone,
                x.Email,
                Qq = canReadFullProfile ? x.Qq : null,
                x.WeChat,
                x.EmergencyContactName,
                x.EmergencyContactRelationship,
                x.EmergencyContactPhone,
                x.SpecialTags,
                x.SpecialNeeds,
                Biography = canReadFullProfile ? x.Biography : null,
                Notes = canReadFullProfile ? x.Notes : null,
                DormitoryBuildingName = db.DormitoryOccupancies
                    .Where(occupancy => occupancy.StudentId == x.Id)
                    .Select(occupancy => occupancy.DormitoryBed!.DormitoryRoom!.DormitoryBuilding!.Name)
                    .SingleOrDefault(),
                DormitoryRoomNumber = db.DormitoryOccupancies
                    .Where(occupancy => occupancy.StudentId == x.Id)
                    .Select(occupancy => occupancy.DormitoryBed!.DormitoryRoom!.RoomNumber)
                    .SingleOrDefault(),
                DormitoryCapacity = db.DormitoryOccupancies
                    .Where(occupancy => occupancy.StudentId == x.Id)
                    .Select(occupancy => (int?)occupancy.DormitoryBed!.DormitoryRoom!.Beds.Count(bed => bed.IsEnabled))
                    .SingleOrDefault(),
                DormitoryOccupantCount = db.DormitoryOccupancies
                    .Where(occupancy => occupancy.StudentId == x.Id)
                    .Select(occupancy => (int?)occupancy.DormitoryBed!.DormitoryRoom!.Beds.Count(bed => bed.Occupancy != null))
                    .SingleOrDefault(),
                DormitoryBedNumber = db.DormitoryOccupancies
                    .Where(occupancy => occupancy.StudentId == x.Id)
                    .Select(occupancy => occupancy.DormitoryBed!.BedNumber)
                    .SingleOrDefault(),
                x.UserId,
                x.IsArchived, x.ArchivedAt, x.ArchiveReason, x.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<object>(items, total, page, pageSize);
    }

    internal async Task<object> GetStudentCurrentCourses(
        Guid[] studentIds,
        CancellationToken cancellationToken)
    {
        var requestedIds = studentIds.Distinct().Take(100).ToArray();
        if (requestedIds.Length == 0) return Array.Empty<object>();

        var students = await ApplyStudentScope(db.Students.AsNoTracking())
            .WhereIn(requestedIds, x => x.Id)
            .Select(x => new CurrentCourseStudent(x.Id, x.AdministrativeClassId))
            .ToListAsync(cancellationToken);
        var summaries = await StudentCurrentCourseQuery.GetAsync(
            db,
            students,
            cancellationToken);
        return students.Select(student => new
        {
            student.Id,
            CurrentCourses = summaries[student.Id].Courses,
            summaries[student.Id].TotalCredits
        });
    }

    private IQueryable<Teacher> ApplyTeacherScope(IQueryable<Teacher> source)
    {
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x => x.CollegeId == scope.RestrictedCollegeId);
        if (scope.Scope == DataScope.Class)
        {
            return source.Where(teacher => db.TeachingTasks.Any(task =>
                task.Teachers.Any(item => item.TeacherId == teacher.Id) &&
                task.Classes.Any(item =>
                    item.AdministrativeClass!.CounselorUserId == scope.UserId)));
        }

        var userId = scope.UserId;
        return scope.IsInRole(SystemRoles.Teacher)
            ? source.Where(x => x.UserId == userId)
            : source.Where(_ => false);
    }

    private IQueryable<Student> ApplyStudentScope(IQueryable<Student> source) =>
        AcademicDataScopeQueries.ForPersonnelStudents(source, db, currentUserDataScope.Current);

    private static int NormalizePage(int page) => Math.Max(1, page);
    private static int NormalizePageSize(int pageSize) => Math.Clamp(pageSize, 10, 100);
}

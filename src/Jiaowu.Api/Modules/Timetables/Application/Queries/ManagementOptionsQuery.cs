using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Timetables.Application.Queries;

internal sealed class ManagementOptionsQuery(AppDbContext db, CurrentUserScope scope)
{
    public async Task<object> GetOptions(
        Guid academicTermId,
        CancellationToken cancellationToken)
    {
        var collegeId = scope.RestrictedCollegeId;
        var classes = db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.IsEnabled && x.Major!.IsEnabled && x.Major.College!.IsEnabled);
        var teachers = db.Teachers.AsNoTracking()
            .Where(x => x.Status == TeacherStatus.Active && x.College!.IsEnabled);
        var colleges = db.Colleges.AsNoTracking().Where(x => x.IsEnabled);
        var majors = db.Majors.AsNoTracking().Where(x => x.IsEnabled);
        if (collegeId.HasValue)
        {
            classes = classes.Where(x => x.Major!.CollegeId == collegeId.Value);
            teachers = teachers.Where(x => x.CollegeId == collegeId.Value);
            colleges = colleges.Where(x => x.Id == collegeId.Value);
            majors = majors.Where(x => x.CollegeId == collegeId.Value);
        }

        var plans = await db.SchedulePlans.AsNoTracking()
            .Where(x =>
                x.AcademicTermId == academicTermId &&
                x.Status != SchedulePlanStatus.Archived)
            .OrderByDescending(x => x.Status == SchedulePlanStatus.Published)
            .ThenByDescending(x => x.UpdatedAt)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Version,
                x.Status,
                x.PublishedAt,
                x.UpdatedAt,
                EntryCount = x.Entries.Count
            })
            .ToListAsync(cancellationToken);
        var classOptions = await classes
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.Grade,
                x.MajorId,
                MajorName = x.Major!.Name,
                CollegeId = x.Major.CollegeId,
                CollegeName = x.Major.College!.Name
            })
            .ToListAsync(cancellationToken);
        var teacherOptions = await teachers
            .OrderBy(x => x.TeacherNumber)
            .Select(x => new
            {
                x.Id,
                x.TeacherNumber,
                x.Name,
                x.Title,
                x.CollegeId,
                CollegeName = x.College!.Name
            })
            .ToListAsync(cancellationToken);
        var campusOptions = await db.Campuses.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.SortOrder)
            .Select(x => new { x.Id, x.Code, x.Name })
            .ToListAsync(cancellationToken);
        var buildingOptions = await db.Buildings.AsNoTracking()
            .Where(x => x.IsEnabled && x.Campus!.IsEnabled)
            .OrderBy(x => x.SortOrder)
            .Select(x => new { x.Id, x.Code, x.Name, x.CampusId })
            .ToListAsync(cancellationToken);
        var classroomOptions = await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled && x.Building!.IsEnabled && x.Building.Campus!.IsEnabled)
            .OrderBy(x => x.Building!.Code)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.Capacity,
                x.BuildingId,
                BuildingName = x.Building!.Name,
                CampusId = x.Building.CampusId,
                CampusName = x.Building.Campus!.Name
            })
            .ToListAsync(cancellationToken);
        return new
        {
            Plans = plans,
            Colleges = await colleges.OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Code, x.Name })
                .ToListAsync(cancellationToken),
            Majors = await majors.OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Code, x.Name, x.CollegeId })
                .ToListAsync(cancellationToken),
            Classes = classOptions,
            Teachers = teacherOptions,
            Campuses = campusOptions,
            Buildings = buildingOptions,
            Classrooms = classroomOptions
        };
    }

    public async Task<List<object?[]>> DisplayLinksAsync(Guid[] classroomIds, Guid[] buildingIds, CancellationToken cancellationToken)
    {
        var classrooms = await db.Classrooms.AsNoTracking().WhereIn(classroomIds, x => x.Id)
            .OrderBy(x => x.Building!.Name).ThenBy(x => x.Code)
            .Select(x => new object?[] { SharedResourceText.Get("Exports.VenueDisplay.ClassroomToday"), x.Building!.Name + " · " + x.Name, "/venue-display/classroom/" + x.Id })
            .ToListAsync(cancellationToken);
        var buildings = await db.Buildings.AsNoTracking().WhereIn(buildingIds, x => x.Id).OrderBy(x => x.Name)
            .Select(x => new object?[] { SharedResourceText.Get("Exports.VenueDisplay.BuildingVacancy"), x.Name, "/venue-display/building/" + x.Id })
            .ToListAsync(cancellationToken);
        return classrooms.Concat(buildings).ToList();
    }
}

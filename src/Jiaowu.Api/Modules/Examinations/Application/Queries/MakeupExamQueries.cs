using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed class MakeupExamQueries(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, ExamSessionQueries timeSlots)
{
    public async Task<ExamResult> GetPlansAsync(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = db.MakeupExamPlans.AsNoTracking().AsQueryable();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (!IsManager())
            source = source.Where(x => x.Status == MakeupExamPlanStatus.Published);
        return ExamResult.Found(await source.OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                TermIsCurrent = x.AcademicTerm.IsCurrent,
                TermIsArchived = x.AcademicTerm.IsArchived,
                x.Status,
                SessionCount = x.Sessions.Count,
                x.Notes,
                x.PublishedAt
            }).ToListAsync(cancellationToken));
    }

    public async Task<ExamResult> GetPlanAsync(Guid id, CancellationToken cancellationToken)
    {
        var manager = IsManager();
        var teacher = currentUserDataScope.Current.IsInRole(SystemRoles.Teacher);
        var userId = currentUserDataScope.Current.UserId;
        var plan = await db.MakeupExamPlans.AsNoTracking()
            .Where(x => x.Id == id && (manager || x.Status == MakeupExamPlanStatus.Published))
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.Notes,
                x.PublishedAt,
                Sessions = x.Sessions.OrderBy(item => item.ExamDate)
                    .ThenBy(item => item.StartPeriod).ThenBy(item => item.Id).Select(item => new
                    {
                        item.Id,
                        item.TeachingTaskId,
                        item.TeachingTask!.TaskNumber,
                        TaskName = item.TeachingTask.Name,
                        CourseCode = item.TeachingTask.Course!.Code,
                        CourseName = item.TeachingTask.Course.Name,
                        item.ClassroomId,
                        ClassroomName = item.Classroom != null ? item.Classroom.Name : null,
                        BuildingName = item.Classroom != null ? item.Classroom.Building!.Name : null,
                        ClassroomCapacity = item.Classroom != null ? (int?)item.Classroom.Capacity : null,
                        item.ExamDate,
                        item.StartPeriod,
                        item.PeriodCount,
                        item.StartsAt,
                        item.EndsAt,
                        item.RequiredBuildingId,
                        item.RequiredBuildingIds,
                        RequiredBuildingName = item.RequiredBuilding != null
                            ? item.RequiredBuilding.Name : null,
                        item.RequiredInvigilatorCount,
                        item.Notes,
                        InvigilatorIds = item.Invigilators.Select(i => i.TeacherId),
                        InvigilatorNames = item.Invigilators.Select(i => i.Teacher!.Name),
                        EnrolledCount = item.Enrollments.Count,
                        Enrollments = item.Enrollments
                            .Where(e => manager || teacher && e.MakeupExamSession!.TeachingTask!.Teachers
                                .Any(t => t.Teacher!.UserId == userId))
                            .OrderBy(e => e.Student!.StudentNumber)
                            .Select(e => new
                            {
                                e.StudentId,
                                e.Student!.StudentNumber,
                                e.Student.Name,
                                ClassName = e.Student.AdministrativeClass!.Name,
                                e.Reason,
                                SourceGradeRecordId = manager ? e.SourceGradeRecordId : null,
                                SourceDeferredExamId = manager ? e.SourceDeferredExamId : null,
                                e.MakeupScore
                            })
                    })
            }).FirstOrDefaultAsync(cancellationToken);
        return plan is null ? ExamResult.Missing() : ExamResult.Found(plan);
    }

    public async Task<ExamResult> GetAvailableClassroomsAsync(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? requiredBuildingId,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken)
    {
        var timeResult = await timeSlots.ResolveExamTimeAsync(
            academicTermId, examDate, startPeriod, periodCount, cancellationToken);
        if (timeResult.Error is not null) return timeResult.Error;
        var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

        var query = db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled);

        if (requiredBuildingId.HasValue)
            query = query.Where(x => x.BuildingId == requiredBuildingId.Value);

        var occupiedQuery = db.MakeupExamSessions.AsNoTracking()
            .Where(x => x.ClassroomId != null &&
                        x.StartsAt < endsAt && startsAt < x.EndsAt);
        if (planId.HasValue)
            occupiedQuery = occupiedQuery.Where(x => x.MakeupExamPlanId == planId.Value);
        if (excludeSessionId.HasValue)
            occupiedQuery = occupiedQuery.Where(x => x.Id != excludeSessionId.Value);

        var occupiedIds = await occupiedQuery.Select(x => x.ClassroomId!.Value)
            .ToListAsync(cancellationToken);

        if (occupiedIds.Count > 0)
            query = query.WhereNotIn(occupiedIds, x => x.Id);

        return ExamResult.Found(await query.OrderBy(x => x.Building!.Name)
            .ThenBy(x => x.Capacity).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Capacity,
                x.RoomType,
                x.BuildingId,
                BuildingName = x.Building!.Name
            }).ToListAsync(cancellationToken));
    }

    public async Task<ExamResult> GetAvailableTeachersAsync(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken)
    {
        var timeResult = await timeSlots.ResolveExamTimeAsync(
            academicTermId, examDate, startPeriod, periodCount, cancellationToken);
        if (timeResult.Error is not null) return timeResult.Error;
        var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

        var busyQuery = db.MakeupExamSessionInvigilators.AsNoTracking()
            .Where(x => x.MakeupExamSession!.StartsAt < endsAt &&
                        startsAt < x.MakeupExamSession!.EndsAt);
        if (planId.HasValue)
            busyQuery = busyQuery.Where(x =>
                x.MakeupExamSession!.MakeupExamPlanId == planId.Value);
        if (excludeSessionId.HasValue)
            busyQuery = busyQuery.Where(x => x.MakeupExamSessionId != excludeSessionId.Value);

        var busyIds = await busyQuery.Select(x => x.TeacherId)
            .ToListAsync(cancellationToken);

        return ExamResult.Found(await db.Teachers.AsNoTracking()
            .Where(x => x.Status == TeacherStatus.Active)
            .WhereNotIn(busyIds, x => x.Id)
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.TeacherNumber,
                x.Name,
                x.Title,
                CollegeName = x.College!.Name
            }).ToListAsync(cancellationToken));
    }

    private bool IsManager() =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);
}

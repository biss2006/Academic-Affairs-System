using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Timetables.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Timetables.Application.Queries;

internal sealed class PublishedTimetableQueries(
    AppDbContext db, TimetableDataService timetableDataService, IAppCache cache)
{
    public Task<TimetableOptionsResponse> OptionsAsync(CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            AppCacheKeys.TimetableOptions,
            LoadOptionsAsync,
            AppCacheProfile.ReferenceData,
            [
                AppCacheTags.BaseData,
                AppCacheTags.Timetables,
                AppCacheTags.TimetableOptions
            ],
            cancellationToken);

    public Task<TimetableData?> GetPublishedTimetableAsync(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            AppCacheKeys.PublishedTimetable(
                resourceType.ToString().ToLowerInvariant(),
                resourceId,
                academicTermId),
            token => timetableDataService.BuildAsync(
                resourceType,
                resourceId,
                academicTermId,
                null,
                false,
                null,
                null,
                token),
            AppCacheProfile.PublishedTimetable,
            [AppCacheTags.BaseData, AppCacheTags.Timetables],
            cancellationToken);

    private async Task<TimetableOptionsResponse> LoadOptionsAsync(
        CancellationToken cancellationToken)
    {
        var terms = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderByDescending(x => x.StartDate)
            .Select(x => new TimetableTermOption(
                x.Id,
                x.Name,
                x.AcademicYear,
                x.Season,
                x.StartDate,
                x.EndDate,
                x.IsCurrent,
                x.IsArchived,
                db.SchedulePlans.Any(plan =>
                    plan.AcademicTermId == x.Id &&
                    plan.Status == SchedulePlanStatus.Published) ||
                db.TeachingTasks.Any(task =>
                    task.AcademicTermId == x.Id &&
                    task.Status == TeachingTaskStatus.Published &&
                    task.SchedulingMode == TeachingTaskSchedulingMode.Flexible) ||
                db.ExamPlans.Any(plan =>
                    plan.AcademicTermId == x.Id &&
                    plan.Status == ExamPlanStatus.Published)))
            .ToListAsync(cancellationToken);
        var defaultTermId = terms.FirstOrDefault(x => x.IsCurrent)?.Id
            ?? terms.FirstOrDefault(x => x.HasPublishedTimetable)?.Id;
        var classes = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.IsEnabled && x.Major!.IsEnabled && x.Major.College!.IsEnabled)
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Code)
            .Select(x => new TimetableClassOption(
                x.Id,
                x.Code,
                x.Name,
                x.Grade,
                x.MajorId,
                x.Major!.Name,
                x.Major.CollegeId,
                x.Major.College!.Name,
                defaultTermId.HasValue &&
                (db.ScheduleEntries.Any(entry =>
                     entry.SchedulePlan!.AcademicTermId == defaultTermId.Value &&
                     entry.SchedulePlan.Status == SchedulePlanStatus.Published &&
                     entry.TeachingTask!.Classes.Any(item =>
                         item.AdministrativeClassId == x.Id)) ||
                 db.TeachingTasks.Any(task =>
                     task.AcademicTermId == defaultTermId.Value &&
                     task.Status == TeachingTaskStatus.Published &&
                     task.SchedulingMode == TeachingTaskSchedulingMode.Flexible &&
                     task.Classes.Any(item => item.AdministrativeClassId == x.Id)) ||
                 db.ExamSessions.Any(session =>
                     session.ExamPlan!.AcademicTermId == defaultTermId.Value &&
                     session.ExamPlan.Status == ExamPlanStatus.Published &&
                     session.TeachingTask!.Classes.Any(item =>
                         item.AdministrativeClassId == x.Id)))))
            .ToListAsync(cancellationToken);
        var colleges = await db.Colleges.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.Code)
            .Select(x => new TimetableCollegeOption(x.Id, x.Code, x.Name))
            .ToListAsync(cancellationToken);
        var majors = await db.Majors.AsNoTracking()
            .Where(x => x.IsEnabled && x.College!.IsEnabled)
            .OrderBy(x => x.Code)
            .Select(x => new TimetableMajorOption(
                x.Id, x.Code, x.Name, x.CollegeId))
            .ToListAsync(cancellationToken);
        return new TimetableOptionsResponse(terms, colleges, majors, classes);
    }
}

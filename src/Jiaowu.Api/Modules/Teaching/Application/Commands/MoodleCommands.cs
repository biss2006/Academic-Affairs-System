using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Teaching.Application.Commands;

internal abstract record MoodleResult
{
    internal sealed record Missing : MoodleResult;
    internal sealed record Denied : MoodleResult;
    internal sealed record Saved : MoodleResult;
    internal sealed record Invalid(string Detail) : MoodleResult;
    internal sealed record Conflict(string Detail) : MoodleResult;
    internal sealed record RemoteFailure(string Title, string Detail) : MoodleResult;
    internal sealed record Linked(string Url) : MoodleResult;
    internal sealed record Enrolled(int Count) : MoodleResult;
}

internal sealed class MoodleCommands(AppDbContext db, ICurrentUserDataScope scope, MoodleCourseClient moodle)
{
    public async Task<MoodleResult> SetCategoryMappingAsync(Guid collegeId, Guid academicTermId, int moodleCategoryId, CancellationToken ct)
    {
        if (moodleCategoryId <= 0 || !await db.Colleges.AnyAsync(x => x.Id == collegeId, ct) ||
            !await db.AcademicTerms.AnyAsync(x => x.Id == academicTermId, ct))
            return new MoodleResult.Invalid(SharedResourceText.Get("MoodleCourses.Messages.InvalidCategoryMapping"));
        var item = await db.MoodleCategoryMappings.SingleOrDefaultAsync(x => x.CollegeId == collegeId && x.AcademicTermId == academicTermId, ct);
        if (item is null)
        {
            item = new MoodleCategoryMapping { CollegeId = collegeId, AcademicTermId = academicTermId };
            db.MoodleCategoryMappings.Add(item);
        }
        item.MoodleCategoryId = moodleCategoryId;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.MappingChanged")); }
        return new MoodleResult.Saved();
    }

    public async Task<MoodleResult> DeleteCategoryMappingAsync(Guid id, CancellationToken ct)
    {
        var item = await db.MoodleCategoryMappings.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return new MoodleResult.Missing();
        db.MoodleCategoryMappings.Remove(item);
        await db.SaveChangesAsync(ct);
        return new MoodleResult.Saved();
    }

    public async Task<MoodleResult> SyncStudentsAsync(Guid id, CancellationToken ct)
    {
        var task = await db.TeachingTasks.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.Status, x.MoodleCourseUrl, x.Course!.CollegeId, x.Course.Nature,
                IsTeacher = x.Teachers.Any(t => t.Teacher!.UserId == scope.Current.UserId) }).SingleOrDefaultAsync(ct);
        if (task is null) return new MoodleResult.Missing();
        var authorized = TeachingTaskMaintenancePolicy.CanManage(scope.Current, task.CollegeId, task.Nature) ||
            scope.Current.IsInRole(SystemRoles.Teacher) && task.IsTeacher;
        if (!authorized) return new MoodleResult.Denied();
        if (task.Status != TeachingTaskStatus.Published || task.MoodleCourseUrl is null)
            return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.PublishAndLinkFirst"));
        var numbers = await TeachingTaskRosterQuery.ForTask(db, id).AsNoTracking()
            .OrderBy(x => x.StudentNumber).Select(x => x.StudentNumber).ToListAsync(ct);
        try
        {
            await moodle.SyncStudentsAsync(task.MoodleCourseUrl, numbers, ct);
            return new MoodleResult.Enrolled(numbers.Count);
        }
        catch (MoodleIntegrationException ex)
        {
            return new MoodleResult.RemoteFailure(SharedResourceText.Get("MoodleCourses.Messages.StudentImportFailed"), ex.Message);
        }
    }

    public async Task<MoodleResult> SyncTeachersAsync(Guid id, CancellationToken ct)
    {
        var query = db.TeachingTasks.AsNoTracking().Include(x => x.Course).Include(x => x.Teachers).ThenInclude(x => x.Teacher).AsQueryable();
        var task = await query.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return new MoodleResult.Missing();
        if (!CanManageOrTeach(task)) return new MoodleResult.Denied();
        if (task.Status != TeachingTaskStatus.Published || task.MoodleCourseUrl is null)
            return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.PublishAndLinkFirst"));
        try
        {
            await moodle.SyncTeachersAsync(task.MoodleCourseUrl, task.Teachers.Select(x => x.Teacher!.TeacherNumber).ToArray(), ct);
            return new MoodleResult.Saved();
        }
        catch (MoodleIntegrationException ex)
        {
            return new MoodleResult.RemoteFailure(SharedResourceText.Get("MoodleCourses.Messages.TeacherSyncFailed"), ex.Message);
        }
    }

    public async Task<MoodleResult> CreateAsync(Guid id, CancellationToken ct)
    {
        var query = db.TeachingTasks.AsNoTracking().Include(x => x.Course).Include(x => x.Teachers).ThenInclude(x => x.Teacher).AsQueryable();
        var task = await query.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return new MoodleResult.Missing();
        if (!CanManageOrTeach(task)) return new MoodleResult.Denied();
        if (task.Status != TeachingTaskStatus.Published) return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.PublishedTaskRequired"));
        if (task.MoodleCourseUrl is not null) return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.CourseAlreadyLinked"));
        try
        {
            var categoryId = await CategoryForTaskAsync(task, ct);
            var url = await moodle.CreateOrRecoverAsync(task.Id, task.TaskNumber, task.Name, ct, categoryId);
            var updated = await db.TeachingTasks.Where(x => x.Id == id && x.MoodleCourseUrl == null && x.Status == TeachingTaskStatus.Published)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.MoodleCourseUrl, url), ct);
            if (updated == 0) return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.TaskOrLinkChanged"));
            return new MoodleResult.Linked(url);
        }
        catch (MoodleIntegrationException ex)
        {
            return new MoodleResult.RemoteFailure(SharedResourceText.Get("MoodleCourses.Messages.CourseCreationFailed"), ex.Message);
        }
    }

    public async Task<MoodleResult> CopyAsync(Guid id, long templateId, CancellationToken ct)
    {
        var query = db.TeachingTasks.AsNoTracking().Include(x => x.Course).Include(x => x.Teachers).ThenInclude(x => x.Teacher).AsQueryable();
        var task = await query.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return new MoodleResult.Missing();
        if (!CanManageOrTeach(task)) return new MoodleResult.Denied();
        if (!TeachingTaskMaintenancePolicy.CanManage(scope.Current, task.Course!.CollegeId, task.Course.Nature))
        {
            var links = await db.TeachingTasks.AsNoTracking().Where(x => x.MoodleCourseUrl != null && x.Teachers.Any(t => t.Teacher!.UserId == scope.Current.UserId))
                .Select(x => x.MoodleCourseUrl!).ToListAsync(ct);
            if (!links.Any(url => moodle.IsCourseIdLink(url, templateId))) return new MoodleResult.Denied();
        }
        if (task.Status != TeachingTaskStatus.Published || task.MoodleCourseUrl is not null)
            return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.PublishedUnlinkedTaskRequired"));
        try
        {
            var categoryId = await CategoryForTaskAsync(task, ct);
            var url = await moodle.CopyCourseAsync(task.Id, task.TaskNumber, task.Name, templateId, ct, categoryId);
            var updated = await db.TeachingTasks.Where(x => x.Id == id && x.MoodleCourseUrl == null && x.Status == TeachingTaskStatus.Published)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.MoodleCourseUrl, url), ct);
            if (updated == 0) return new MoodleResult.Conflict(SharedResourceText.Get("MoodleCourses.Messages.TaskChangedAfterCopy"));
            return new MoodleResult.Linked(url);
        }
        catch (MoodleIntegrationException ex)
        {
            return new MoodleResult.RemoteFailure(SharedResourceText.Get("MoodleCourses.Messages.CourseCopyFailed"), SharedResourceText.Get("MoodleCourses.Messages.CheckIncompleteCopy", ex.Message));
        }
    }

    private async Task<int> CategoryForTaskAsync(TeachingTask task, CancellationToken ct) =>
        await db.MoodleCategoryMappings.AsNoTracking()
            .Where(x => x.CollegeId == task.Course!.CollegeId && x.AcademicTermId == task.AcademicTermId)
            .Select(x => (int?)x.MoodleCategoryId).SingleOrDefaultAsync(ct) ?? -1;

    private bool CanManageOrTeach(TeachingTask task) =>
        TeachingTaskMaintenancePolicy.CanManage(scope.Current, task.Course!.CollegeId, task.Course.Nature) ||
        scope.Current.IsInRole(SystemRoles.Teacher) && task.Teachers.Any(t => t.Teacher!.UserId == scope.Current.UserId);
}

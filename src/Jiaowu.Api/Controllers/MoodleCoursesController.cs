using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Teacher)]
[Route("api/moodle-courses")]
public sealed class MoodleCoursesController(AppDbContext db, ICurrentUserDataScope scope, MoodleCourseClient moodle) : ControllerBase
{
    [HttpGet("availability")]
    public ActionResult Availability() => Ok(new { available = moodle.IsConfigured, teacherSync = moodle.CanSyncTeachers, studentSync = moodle.CanSyncStudents });

    [HttpGet("category-mappings")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> GetCategoryMappings(CancellationToken ct) =>
        Ok(await db.MoodleCategoryMappings.AsNoTracking().OrderBy(x => x.CollegeId).ThenBy(x => x.AcademicTermId)
            .Select(x => new { x.Id, x.CollegeId, x.AcademicTermId, x.MoodleCategoryId }).ToListAsync(ct));

    [HttpPut("category-mappings")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> SetCategoryMapping(MoodleCategoryMappingRequest request, CancellationToken ct)
    {
        if (request.MoodleCategoryId <= 0 || !await db.Colleges.AnyAsync(x => x.Id == request.CollegeId, ct) ||
            !await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId, ct))
            return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.InvalidCategoryMapping"), Status = 400 });
        var item = await db.MoodleCategoryMappings.SingleOrDefaultAsync(x => x.CollegeId == request.CollegeId && x.AcademicTermId == request.AcademicTermId, ct);
        if (item is null)
        {
            item = new MoodleCategoryMapping { CollegeId = request.CollegeId, AcademicTermId = request.AcademicTermId };
            db.MoodleCategoryMappings.Add(item);
        }
        item.MoodleCategoryId = request.MoodleCategoryId;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.MappingChanged"), Status = 409 }); }
        return NoContent();
    }

    [HttpDelete("category-mappings/{id:guid}")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> DeleteCategoryMapping(Guid id, CancellationToken ct)
    {
        var item = await db.MoodleCategoryMappings.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return NotFound();
        db.MoodleCategoryMappings.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("teaching-tasks/{id:guid}/students")]
    public async Task<ActionResult> SyncStudents(Guid id, CancellationToken ct)
    {
        var task = await db.TeachingTasks.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.Status, x.MoodleCourseUrl, x.Course!.CollegeId, x.Course.Nature,
                IsTeacher = x.Teachers.Any(t => t.Teacher!.UserId == scope.Current.UserId) }).SingleOrDefaultAsync(ct);
        if (task is null) return NotFound();
        var authorized = TeachingTaskMaintenancePolicy.CanManage(scope.Current, task.CollegeId, task.Nature) ||
            scope.Current.IsInRole(SystemRoles.Teacher) && task.IsTeacher;
        if (!authorized) return Forbid();
        if (task.Status != TeachingTaskStatus.Published || task.MoodleCourseUrl is null)
            return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.PublishAndLinkFirst"), Status = 409 });
        var numbers = await TeachingTaskRosterQuery.ForTask(db, id).AsNoTracking()
            .OrderBy(x => x.StudentNumber).Select(x => x.StudentNumber).ToListAsync(ct);
        try
        {
            await moodle.SyncStudentsAsync(task.MoodleCourseUrl, numbers, ct);
            return Ok(new { count = numbers.Count });
        }
        catch (MoodleIntegrationException ex)
        {
            return StatusCode(502, new ProblemDetails { Title = SharedResourceText.Get("MoodleCourses.Messages.StudentImportFailed"), Detail = ex.Message, Status = 502 });
        }
    }

    [HttpPost("teaching-tasks/{id:guid}/teachers")]
    public async Task<ActionResult> SyncTeachers(Guid id, CancellationToken ct)
    {
        var query = db.TeachingTasks.AsNoTracking().Include(x => x.Course).Include(x => x.Teachers).ThenInclude(x => x.Teacher).AsQueryable();
        var task = await query.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return NotFound();
        if (!CanManageOrTeach(task)) return Forbid();
        if (task.Status != TeachingTaskStatus.Published || task.MoodleCourseUrl is null)
            return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.PublishAndLinkFirst"), Status = 409 });
        try
        {
            await moodle.SyncTeachersAsync(task.MoodleCourseUrl, task.Teachers.Select(x => x.Teacher!.TeacherNumber).ToArray(), ct);
            return NoContent();
        }
        catch (MoodleIntegrationException ex)
        {
            return StatusCode(502, new ProblemDetails { Title = SharedResourceText.Get("MoodleCourses.Messages.TeacherSyncFailed"), Detail = ex.Message, Status = 502 });
        }
    }

    [HttpPost("teaching-tasks/{id:guid}")]
    public async Task<ActionResult> Create(Guid id, CancellationToken ct)
    {
        var query = db.TeachingTasks.AsNoTracking().Include(x => x.Course).Include(x => x.Teachers).ThenInclude(x => x.Teacher).AsQueryable();
        var task = await query.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return NotFound();
        if (!CanManageOrTeach(task)) return Forbid();
        if (task.Status != TeachingTaskStatus.Published) return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.PublishedTaskRequired"), Status = 409 });
        if (task.MoodleCourseUrl is not null) return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.CourseAlreadyLinked"), Status = 409 });
        try
        {
            var categoryId = await CategoryForTaskAsync(task, ct);
            var url = await moodle.CreateOrRecoverAsync(task.Id, task.TaskNumber, task.Name, ct, categoryId);
            var updated = await db.TeachingTasks.Where(x => x.Id == id && x.MoodleCourseUrl == null && x.Status == TeachingTaskStatus.Published)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.MoodleCourseUrl, url), ct);
            if (updated == 0) return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.TaskOrLinkChanged"), Status = 409 });
            return Ok(new { url });
        }
        catch (MoodleIntegrationException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new ProblemDetails { Title = SharedResourceText.Get("MoodleCourses.Messages.CourseCreationFailed"), Detail = ex.Message, Status = StatusCodes.Status502BadGateway });
        }
    }

    [HttpPost("teaching-tasks/{id:guid}/copy")]
    public async Task<ActionResult> Copy(Guid id, MoodleCopyRequest request, CancellationToken ct)
    {
        var query = db.TeachingTasks.AsNoTracking().Include(x => x.Course).Include(x => x.Teachers).ThenInclude(x => x.Teacher).AsQueryable();
        var task = await query.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return NotFound();
        if (!CanManageOrTeach(task)) return Forbid();
        if (!TeachingTaskMaintenancePolicy.CanManage(scope.Current, task.Course!.CollegeId, task.Course.Nature))
        {
            var links = await db.TeachingTasks.AsNoTracking().Where(x => x.MoodleCourseUrl != null && x.Teachers.Any(t => t.Teacher!.UserId == scope.Current.UserId))
                .Select(x => x.MoodleCourseUrl!).ToListAsync(ct);
            if (!links.Any(url => moodle.IsCourseIdLink(url, request.TemplateId))) return Forbid();
        }
        if (task.Status != TeachingTaskStatus.Published || task.MoodleCourseUrl is not null)
            return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.PublishedUnlinkedTaskRequired"), Status = 409 });
        try
        {
            var categoryId = await CategoryForTaskAsync(task, ct);
            var url = await moodle.CopyCourseAsync(task.Id, task.TaskNumber, task.Name, request.TemplateId, ct, categoryId);
            var updated = await db.TeachingTasks.Where(x => x.Id == id && x.MoodleCourseUrl == null && x.Status == TeachingTaskStatus.Published)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.MoodleCourseUrl, url), ct);
            if (updated == 0) return Conflict(new ProblemDetails { Detail = SharedResourceText.Get("MoodleCourses.Messages.TaskChangedAfterCopy"), Status = 409 });
            return Ok(new { url });
        }
        catch (MoodleIntegrationException ex)
        {
            return StatusCode(502, new ProblemDetails { Title = SharedResourceText.Get("MoodleCourses.Messages.CourseCopyFailed"), Detail = ex.Message + " 如已开始复制，请在 Moodle 检查是否产生未完成的课程。", Status = 502 });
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

public sealed record MoodleCopyRequest(long TemplateId);
public sealed record MoodleCategoryMappingRequest(Guid CollegeId, Guid AcademicTermId, int MoodleCategoryId);

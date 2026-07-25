using System.Security.Claims;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/timetables")]
public sealed class TimetablesController(
    AppDbContext db,
    TimetableDataService timetableDataService) : ControllerBase
{
    [HttpGet("options")]
    [AllowAnonymous]
    public async Task<ActionResult> GetOptions(CancellationToken cancellationToken)
    {
        var terms = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderByDescending(x => x.StartDate)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicYear,
                x.Season,
                x.StartDate,
                x.EndDate,
                x.IsCurrent,
                 HasPublishedTimetable = db.SchedulePlans.Any(plan =>
                     plan.AcademicTermId == x.Id &&
                     plan.Status == SchedulePlanStatus.Published) ||
                     db.TeachingTasks.Any(task =>
                         task.AcademicTermId == x.Id &&
                         task.Status == TeachingTaskStatus.Published &&
                         task.SchedulingMode == TeachingTaskSchedulingMode.Flexible)
            })
            .ToListAsync(cancellationToken);
        var defaultTermId = terms.FirstOrDefault(x => x.IsCurrent)?.Id
            ?? terms.FirstOrDefault(x => x.HasPublishedTimetable)?.Id;
        var classes = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.IsEnabled && x.Major!.IsEnabled && x.Major.College!.IsEnabled)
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
                 CollegeName = x.Major.College!.Name,
                 HasPublishedTimetable = defaultTermId.HasValue &&
                     (db.ScheduleEntries.Any(entry =>
                          entry.SchedulePlan!.AcademicTermId == defaultTermId.Value &&
                          entry.SchedulePlan.Status == SchedulePlanStatus.Published &&
                          entry.TeachingTask!.Classes.Any(item =>
                              item.AdministrativeClassId == x.Id)) ||
                      db.TeachingTasks.Any(task =>
                          task.AcademicTermId == defaultTermId.Value &&
                          task.Status == TeachingTaskStatus.Published &&
                          task.SchedulingMode == TeachingTaskSchedulingMode.Flexible &&
                          task.Classes.Any(item => item.AdministrativeClassId == x.Id)))
             })
             .ToListAsync(cancellationToken);
        var colleges = await db.Colleges.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name })
            .ToListAsync(cancellationToken);
        var majors = await db.Majors.AsNoTracking()
            .Where(x => x.IsEnabled && x.College!.IsEnabled)
            .OrderBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name, x.CollegeId })
            .ToListAsync(cancellationToken);
        return Ok(new { Terms = terms, Colleges = colleges, Majors = majors, Classes = classes });
    }

    [HttpGet("classes/{classId:guid}")]
    [AllowAnonymous]
    public Task<ActionResult> GetClassTimetable(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
         BuildTimetableAsync(classId, academicTermId, null, cancellationToken);

    [HttpGet("classes/{classId:guid}/export.xlsx")]
    [AllowAnonymous]
    public async Task<ActionResult> ExportClassTimetable(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await timetableDataService.BuildAsync(
            TimetableResourceType.Class,
            classId,
            academicTermId,
            null,
            false,
            null,
            null,
            cancellationToken);
        if (result is null) return NotFound();
        return ExcelFile(result);
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyTimetable(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new
            {
                x.Id,
                x.AdministrativeClassId,
                x.StudentNumber,
                x.Name
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null)
            return Conflict(new ProblemDetails
            {
                Title = "学生档案未关联",
                Detail = "当前登录账号没有关联学生档案，请联系教务管理员。",
                Status = StatusCodes.Status409Conflict
            });

        return await BuildTimetableAsync(
             student.AdministrativeClassId,
             academicTermId,
             student.Id,
             cancellationToken,
             new TimetableStudentDto(student.StudentNumber, student.Name));
    }

    [HttpGet("mine/export.xlsx")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> ExportMyTimetable(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new
            {
                x.Id,
                x.AdministrativeClassId,
                x.StudentNumber,
                x.Name
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null) return NotFound();
        var result = await timetableDataService.BuildAsync(
            TimetableResourceType.Class,
            student.AdministrativeClassId,
            academicTermId,
            null,
            false,
            student.Id,
            new TimetableStudentDto(student.StudentNumber, student.Name),
            cancellationToken);
        if (result is null) return NotFound();
        return ExcelFile(result);
    }

    private async Task<ActionResult> BuildTimetableAsync(
        Guid classId,
        Guid? academicTermId,
        Guid? studentId,
        CancellationToken cancellationToken,
        TimetableStudentDto? student = null)
    {
        var result = await timetableDataService.BuildAsync(
            TimetableResourceType.Class,
            classId,
            academicTermId,
            null,
            false,
            studentId,
            student,
            cancellationToken);
         return result is null ? NotFound() : Ok(result);
     }

    private ActionResult ExcelFile(TimetableData result)
    {
        var bytes = TimetableExcelExporter.Create(result);
        var fileName =
            $"{SafeFileName(result.Subject.Name)}-{SafeFileName(result.Term.Name)}-课表.xlsx";
        return File(bytes, ExcelWorkbookHelper.ContentType, fileName);
    }

    private static string SafeFileName(string value)
    {
        foreach (var character in Path.GetInvalidFileNameChars())
            value = value.Replace(character, '-');
        return value.Trim();
    }
}

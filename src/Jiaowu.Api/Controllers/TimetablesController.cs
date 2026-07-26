using System.Security.Claims;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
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
    TimetableDataService timetableDataService,
    IAppCache cache) : ControllerBase
{
    [HttpGet("options")]
    [AllowAnonymous]
    public async Task<ActionResult> GetOptions(CancellationToken cancellationToken)
    {
        var result = await cache.GetOrCreateAsync(
            AppCacheKeys.TimetableOptions,
            LoadOptionsAsync,
            AppCacheProfile.ReferenceData,
            [
                AppCacheTags.BaseData,
                AppCacheTags.Timetables,
                AppCacheTags.TimetableOptions
            ],
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("classes/{classId:guid}")]
    [AllowAnonymous]
    public Task<ActionResult> GetClassTimetable(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
         BuildTimetableAsync(classId, academicTermId, null, cancellationToken);

    [HttpGet("teachers/{teacherId:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult> GetTeacherTimetable(
        Guid teacherId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await GetPublishedTimetableAsync(
            TimetableResourceType.Teacher,
            teacherId,
            academicTermId,
            cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("teachers/{teacherId:guid}/export.xlsx")]
    [AllowAnonymous]
    public async Task<ActionResult> ExportTeacherTimetable(
        Guid teacherId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await GetPublishedTimetableAsync(
            TimetableResourceType.Teacher,
            teacherId,
            academicTermId,
            cancellationToken);
        if (result is null) return NotFound();
        return ExcelFile(result);
    }

    [HttpGet("classes/{classId:guid}/export.xlsx")]
    [AllowAnonymous]
    public async Task<ActionResult> ExportClassTimetable(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await GetPublishedTimetableAsync(
            TimetableResourceType.Class,
            classId,
            academicTermId,
            cancellationToken);
        if (result is null) return NotFound();
        return ExcelFile(result);
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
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
        if (student is not null)
        {
            return await BuildTimetableAsync(
                 student.AdministrativeClassId,
                 academicTermId,
                 student.Id,
                 cancellationToken,
                 new TimetableStudentDto(student.StudentNumber, student.Name));
        }

        var teacher = await db.Teachers.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == TeacherStatus.Active)
            .Select(x => new { x.Id })
            .FirstOrDefaultAsync(cancellationToken);
        if (teacher is not null)
        {
            var result = await timetableDataService.BuildAsync(
                TimetableResourceType.Teacher,
                teacher.Id,
                academicTermId,
                null,
                false,
                null,
                null,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }

        return Conflict(new ProblemDetails
        {
            Title = "档案未关联",
            Detail = "当前登录账号没有关联教师或学生档案，请联系教务管理员。",
            Status = StatusCodes.Status409Conflict
        });
    }

    [HttpGet("mine/export.xlsx")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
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
        if (student is not null)
        {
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

        var teacher = await db.Teachers.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == TeacherStatus.Active)
            .Select(x => new { x.Id })
            .FirstOrDefaultAsync(cancellationToken);
        if (teacher is not null)
        {
            var result = await timetableDataService.BuildAsync(
                TimetableResourceType.Teacher,
                teacher.Id,
                academicTermId,
                null,
                false,
                null,
                null,
                cancellationToken);
            if (result is null) return NotFound();
            return ExcelFile(result);
        }

        return NotFound();
    }

    private async Task<ActionResult> BuildTimetableAsync(
        Guid classId,
        Guid? academicTermId,
        Guid? studentId,
        CancellationToken cancellationToken,
        TimetableStudentDto? student = null)
    {
        var result = studentId.HasValue || student is not null
            ? await timetableDataService.BuildAsync(
                TimetableResourceType.Class,
                classId,
                academicTermId,
                null,
                false,
                studentId,
                student,
                cancellationToken)
            : await GetPublishedTimetableAsync(
                TimetableResourceType.Class,
                classId,
                academicTermId,
                cancellationToken);
         return result is null ? NotFound() : Ok(result);
     }

    private Task<TimetableData?> GetPublishedTimetableAsync(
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
                    task.SchedulingMode == TeachingTaskSchedulingMode.Flexible)))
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
                     task.Classes.Any(item => item.AdministrativeClassId == x.Id)))))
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

public sealed record TimetableOptionsResponse(
    IReadOnlyList<TimetableTermOption> Terms,
    IReadOnlyList<TimetableCollegeOption> Colleges,
    IReadOnlyList<TimetableMajorOption> Majors,
    IReadOnlyList<TimetableClassOption> Classes);

public sealed record TimetableTermOption(
    Guid Id,
    string Name,
    string AcademicYear,
    TermSeason Season,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsCurrent,
    bool IsArchived,
    bool HasPublishedTimetable);

public sealed record TimetableCollegeOption(Guid Id, string Code, string Name);

public sealed record TimetableMajorOption(
    Guid Id,
    string Code,
    string Name,
    Guid CollegeId);

public sealed record TimetableClassOption(
    Guid Id,
    string Code,
    string Name,
    int Grade,
    Guid MajorId,
    string MajorName,
    Guid CollegeId,
    string CollegeName,
    bool HasPublishedTimetable);

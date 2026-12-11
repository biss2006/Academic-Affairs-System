using Jiaowu.Api.Infrastructure.Notifications;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/attendance")]
public sealed class AttendanceController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string AttendanceRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Counselor + "," +
        SystemRoles.Teacher;

    [HttpGet("my-tasks")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetMyTasks(
        Guid? academicTermId,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        string? classKeyword = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var tasks = AccessibleTasks().AsNoTracking()
            .Where(x => x.Status == TeachingTaskStatus.Published ||
                        x.Status == TeachingTaskStatus.Closed);
        if (academicTermId.HasValue)
            tasks = tasks.Where(x => x.AcademicTermId == academicTermId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            tasks = tasks.Where(x =>
                x.TaskNumber.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.Course!.Code.Contains(keyword) ||
                x.Course.Name.Contains(keyword));
        }
        if (!string.IsNullOrWhiteSpace(classKeyword))
        {
            classKeyword = classKeyword.Trim();
            tasks = tasks.Where(x => x.Classes.Any(item =>
                item.AdministrativeClass!.Code.Contains(classKeyword) ||
                item.AdministrativeClass.Name.Contains(classKeyword) ||
                item.AdministrativeClass.Major!.Name.Contains(classKeyword)));
        }
        var total = await tasks.CountAsync(cancellationToken);
        var interruptedPairs = TeachingTaskRosterQuery.InterruptedPairs(db);
        var result = await tasks
            .OrderBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.TaskNumber,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course!.Name,
                StudentCount = db.Students.Count(student =>
                    (!counselorOnly ||
                     student.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    student.Status == StudentStatus.Active &&
                    !db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentId == student.Id && effect.TeachingTaskId == x.Id) &&
                    !interruptedPairs.Any(pair => pair.StudentId == student.Id && pair.TeachingTaskId == x.Id) &&
                    (x.Classes.Any(assignment =>
                         assignment.AdministrativeClassId ==
                         student.AdministrativeClassId) ||
                    db.CourseEnrollments.Any(enrollment =>
                        enrollment.StudentId == student.Id &&
                        enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                        enrollment.CourseSelectionOffering!.TeachingTaskId == x.Id))),
                SheetCount = db.AttendanceSheets.Count(sheet =>
                    sheet.TeachingTaskId == x.Id)
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(result, total, page, pageSize));
    }

    [HttpGet("sheets")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetSheets(
        Guid teachingTaskId,
        string? keyword = null,
        AttendanceSheetStatus? status = null,
        AttendanceCheckInMethod? checkInMethod = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var task = await AccessibleTasks().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == teachingTaskId, cancellationToken);
        if (task is null) return NotFound();

        var source = db.AttendanceSheets.AsNoTracking()
            .Where(x => x.TeachingTaskId == teachingTaskId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Name.Contains(keyword) || x.Notes!.Contains(keyword));
        }
        if (status.HasValue)
            source = source.Where(x => x.Status == status.Value);
        if (checkInMethod.HasValue)
            source = source.Where(x => x.CheckInMethod == checkInMethod.Value);

        var total = await source.CountAsync(cancellationToken);
        var sheets = await source
            .OrderByDescending(x => x.AttendanceDate)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AttendanceDate,
                x.PeriodCount,
                x.Status,
                x.CheckInMethod,
                x.CheckInStartsAt,
                x.CheckInEndsAt,
                x.Notes,
                x.SubmittedAt,
                CheckedInCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.CheckInAt != null),
                PresentCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Present),
                AbsentCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Absent),
                LateCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Late),
                LeaveCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Leave),
                ExcusedCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Excused),
                TotalCount = x.Records.Count(r =>
                    !counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId)
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(sheets, total, page, pageSize));
    }

    [HttpPost("sheets")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> CreateSheet(
        AttendanceSheetRequest request,
        CancellationToken cancellationToken)
    {
        var task = await AccessibleTasks().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null) return NotFound();
        if (!await CanManageTaskAsync(request.TeachingTaskId, cancellationToken))
            return Forbid();
        if (!IsTaskOperable(task))
            return ConflictProblem(SharedResourceText.Get("Attendance.Task.ArchivedCannotCreate"));

        var studentIds = await TeachingTaskRosterQuery
            .ForTask(db, request.TeachingTaskId)
            .AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        if (studentIds.Count == 0)
            return ConflictProblem(SharedResourceText.Get("Attendance.Class.NoActiveStudents"));

        var checkInMethod = request.CheckInMethod ?? AttendanceCheckInMethod.Manual;
        if (!Enum.IsDefined(checkInMethod))
            return ConflictProblem(SharedResourceText.Get("Attendance.CheckIn.MethodUnsupported"));

        var now = DateTime.UtcNow;
        DateTime? checkInEndsAt = null;
        string? checkInToken = null;
        if (checkInMethod != AttendanceCheckInMethod.Manual)
        {
            if (request.CheckInDurationMinutes is < 1 or > 180)
                return ConflictProblem(SharedResourceText.Get("Attendance.CheckIn.DurationRange"));
            checkInEndsAt = now.AddMinutes(request.CheckInDurationMinutes!.Value);
        }
        if (checkInMethod == AttendanceCheckInMethod.QrCode)
            checkInToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        if (checkInMethod == AttendanceCheckInMethod.Location)
        {
            if (request.TargetLatitude is < -90 or > 90 ||
                request.TargetLongitude is < -180 or > 180 ||
                request.TargetLatitude is null ||
                request.TargetLongitude is null)
                return ConflictProblem(SharedResourceText.Get("Attendance.CheckIn.LocationRequired"));
            if (request.LocationRadiusMeters is < 20 or > 1000)
                return ConflictProblem(SharedResourceText.Get("Attendance.CheckIn.RadiusRange"));
        }

        var sheet = new AttendanceSheet
        {
            TeachingTaskId = request.TeachingTaskId,
            Name = request.Name.Trim(),
            AttendanceDate = request.AttendanceDate,
            PeriodCount = request.PeriodCount,
            CheckInMethod = checkInMethod,
            CheckInToken = checkInToken,
            CheckInStartsAt = checkInMethod == AttendanceCheckInMethod.Manual
                ? null
                : now,
            CheckInEndsAt = checkInEndsAt,
            TargetLatitude = checkInMethod == AttendanceCheckInMethod.Location
                ? request.TargetLatitude
                : null,
            TargetLongitude = checkInMethod == AttendanceCheckInMethod.Location
                ? request.TargetLongitude
                : null,
            LocationRadiusMeters = checkInMethod == AttendanceCheckInMethod.Location
                ? request.LocationRadiusMeters
                : null,
            Notes = Normalize(request.Notes),
            Records = studentIds.Select(studentId => new AttendanceRecord
            {
                StudentId = studentId,
                Status = checkInMethod == AttendanceCheckInMethod.Manual
                    ? AttendanceStatus.Present
                    : AttendanceStatus.Absent
            }).ToList()
        };
        db.AttendanceSheets.Add(sheet);
        await db.SaveChangesAsync(cancellationToken);
        return Created(string.Empty, new
        {
            sheet.Id,
            sheet.CheckInMethod,
            sheet.CheckInStartsAt,
            sheet.CheckInEndsAt
        });
    }

    [HttpGet("sheets/{id:guid}")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetSheet(Guid id, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var sheet = await db.AttendanceSheets.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.Name,
                x.AttendanceDate,
                x.PeriodCount,
                x.Status,
                x.CheckInMethod,
                x.CheckInStartsAt,
                x.CheckInEndsAt,
                x.TargetLatitude,
                x.TargetLongitude,
                x.LocationRadiusMeters,
                x.Notes,
                x.SubmittedAt,
                TaskStatus = x.TeachingTask!.Status,
                TaskNumber = x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                Records = x.Records
                    .Where(r => !counselorOnly ||
                        r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId)
                    .OrderBy(r => r.Student!.StudentNumber)
                    .Select(r => new
                    {
                        r.StudentId,
                        r.Student!.StudentNumber,
                        r.Student.Name,
                        ClassName = r.Student.AdministrativeClass!.Name,
                        r.Status,
                        r.Notes,
                        r.CheckInAt,
                        r.CheckedInMethod,
                        r.CheckInAccuracyMeters,
                        r.CheckInDistanceMeters
                    })
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return NotFound();
        if (!await AccessibleTasks().AsNoTracking()
                .AnyAsync(x => x.Id == sheet.TeachingTaskId, cancellationToken))
            return NotFound();

        // Load exemption/deferred in separate query to avoid SQL APPLY (unsupported on SQLite)
        var exemptStudentIds = await db.CourseExemptions
            .Where(e => e.TeachingTaskId == sheet.TeachingTaskId && e.Status == ApprovalStatus.Approved)
            .Select(e => e.StudentId).ToHashSetAsync(cancellationToken);
        var deferredStudentIds = await db.DeferredExams
            .Where(e => e.TeachingTaskId == sheet.TeachingTaskId && e.Status == ApprovalStatus.Approved)
            .Select(e => e.StudentId).ToHashSetAsync(cancellationToken);

        var canManage = await CanManageTaskAsync(
            sheet.TeachingTaskId,
            cancellationToken);
        var canEdit = sheet.Status == AttendanceSheetStatus.Draft &&
                      sheet.TaskStatus == TeachingTaskStatus.Published && canManage;
        var now = DateTime.UtcNow;
        var attempts = await db.AttendanceCheckInAttempts.AsNoTracking()
            .Where(x => x.AttendanceSheetId == id)
            .Select(x => new
            {
                x.StudentId,
                x.CreatedAt,
                x.IsSuccessful,
                x.FailureCode,
                x.DeviceIdentifierHash,
                x.DevicePlatform,
                x.IpAddress,
                x.RiskFlags
            })
            .ToListAsync(cancellationToken);
        var attemptsByStudent = attempts
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(a => a.CreatedAt).ToList());
        var deviceHashes = attempts
            .Where(x => x.IsSuccessful && x.DeviceIdentifierHash != null)
            .Select(x => x.DeviceIdentifierHash!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var deviceReuseCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (deviceHashes.Count > 0)
        {
            var reuseRows = await db.AttendanceCheckInAttempts.AsNoTracking()
                .Where(x =>
                    x.IsSuccessful &&
                    x.CreatedAt >= now.AddHours(-24) &&
                    x.DeviceIdentifierHash != null)
                .WhereIn(deviceHashes, x => x.DeviceIdentifierHash!)
                .GroupBy(x => x.DeviceIdentifierHash!)
                .Select(x => new
                {
                    DeviceIdentifierHash = x.Key,
                    StudentCount = x.Select(a => a.StudentId).Distinct().Count()
                })
                .ToListAsync(cancellationToken);
            deviceReuseCounts = reuseRows.ToDictionary(
                x => x.DeviceIdentifierHash,
                x => x.StudentCount,
                StringComparer.Ordinal);
        }

        var responseRecords = sheet.Records.Select(r =>
        {
            var studentAttempts = attemptsByStudent.GetValueOrDefault(r.StudentId) ?? [];
            var latestSuccess = studentAttempts.FirstOrDefault(x => x.IsSuccessful);
            var riskFlags = studentAttempts
                .SelectMany(x => ParseRiskFlags(x.RiskFlags))
                .ToHashSet(StringComparer.Ordinal);
            if (studentAttempts.Count(x => !x.IsSuccessful) >= 3)
                riskFlags.Add("RepeatedFailures");
            if (studentAttempts.Count(x => x.CreatedAt >= now.AddMinutes(-2)) >= 6)
                riskFlags.Add("HighFrequency");
            var sharedDeviceStudentCount = latestSuccess?.DeviceIdentifierHash is { } deviceHash
                ? deviceReuseCounts.GetValueOrDefault(deviceHash)
                : 0;
            if (sharedDeviceStudentCount > 1)
                riskFlags.Add("SharedDevice");
            var sameIpStudentCount = latestSuccess?.IpAddress is { } ipAddress
                ? attempts
                    .Where(x => x.IsSuccessful && x.IpAddress == ipAddress)
                    .Select(x => x.StudentId)
                    .Distinct()
                    .Count()
                : 0;

            return new
            {
                r.StudentId,
                r.StudentNumber,
                r.Name,
                r.ClassName,
                r.Status,
                r.Notes,
                r.CheckInAt,
                r.CheckedInMethod,
                r.CheckInAccuracyMeters,
                r.CheckInDistanceMeters,
                IsExempt = exemptStudentIds.Contains(r.StudentId),
                IsDeferred = deferredStudentIds.Contains(r.StudentId),
                CheckInAudit = latestSuccess is null
                    ? null
                    : new
                    {
                        latestSuccess.IpAddress,
                        latestSuccess.DevicePlatform,
                        DeviceCode = latestSuccess.DeviceIdentifierHash?[..8],
                        SharedDeviceStudentCount = sharedDeviceStudentCount,
                        SameIpStudentCount = sameIpStudentCount
                    },
                AttemptCount = studentAttempts.Count,
                FailedAttemptCount = studentAttempts.Count(x => !x.IsSuccessful),
                RiskFlags = riskFlags.OrderBy(x => x).ToArray()
            };
        }).ToList();
        return Ok(new
        {
            Sheet = new
            {
                sheet.Id,
                sheet.TeachingTaskId,
                sheet.Name,
                sheet.AttendanceDate,
                sheet.PeriodCount,
                sheet.Status,
                sheet.CheckInMethod,
                sheet.CheckInStartsAt,
                sheet.CheckInEndsAt,
                sheet.TargetLatitude,
                sheet.TargetLongitude,
                sheet.LocationRadiusMeters,
                IsCheckInOpen = IsCheckInOpen(
                    sheet.Status,
                    sheet.CheckInMethod,
                    sheet.CheckInStartsAt,
                    sheet.CheckInEndsAt,
                    now),
                CheckedInCount = sheet.Records.Count(r => r.CheckInAt != null),
                sheet.Notes,
                sheet.SubmittedAt,
                sheet.TaskNumber,
                sheet.TaskName,
                sheet.CourseCode,
                sheet.CourseName,
                Records = responseRecords,
                RiskSummary = new
                {
                    RiskStudentCount = responseRecords.Count(x => x.RiskFlags.Length > 0),
                    SharedDeviceStudentCount = responseRecords.Count(
                        x => x.RiskFlags.Contains("SharedDevice")),
                    FrequentAttemptStudentCount = responseRecords.Count(
                        x => x.RiskFlags.Contains("HighFrequency") ||
                             x.RiskFlags.Contains("RepeatedFailures"))
                }
            },
            CanEdit = canEdit,
            CanManagePeriods = canManage
        });
    }

    [HttpPut("sheets/{id:guid}/records")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> UpdateRecords(
        Guid id,
        AttendanceRecordsRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.Records)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanManageSheet(sheet)) return Forbid();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Attendance.Sheet.SubmittedCannotEdit"));

        var recordMap = sheet.Records.ToDictionary(r => r.StudentId);
        foreach (var item in request.Records)
        {
            if (recordMap.TryGetValue(item.StudentId, out var record))
            {
                record.Status = item.Status;
                record.Notes = Normalize(item.Notes);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("sheets/{id:guid}/import")]
    [Authorize(Roles = AttendanceRoles)]
    [TrackExcelImport("attendance", "sheet", "id")]
    public async Task<ActionResult> Import(
        Guid id,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanManageSheet(sheet)) return Forbid();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Attendance.Sheet.SubmittedCannotImport"));

        var rows = await ExcelWorkbookHelper.ReadAsync(
            file,
            new HashSet<string> { "学号", "考勤状态" },
            cancellationToken);
        var studentNumberMap = sheet.Records
            .ToDictionary(r => r.Student!.StudentNumber, r => r);
        var statusMap = new Dictionary<string, AttendanceStatus>(StringComparer.OrdinalIgnoreCase)
        {
            [SharedResourceText.Get("Attendance.Status.Present")] = AttendanceStatus.Present,
            [SharedResourceText.Get("Attendance.Status.Absent")] = AttendanceStatus.Absent,
            [SharedResourceText.Get("Attendance.Status.Late")] = AttendanceStatus.Late,
            [SharedResourceText.Get("Attendance.Status.Leave")] = AttendanceStatus.Leave,
            [SharedResourceText.Get("Attendance.Status.Excused")] = AttendanceStatus.Excused
        };

        var updated = 0;
        foreach (var row in rows)
        {
            var studentNumber = row["学号"];
            var statusText = row["考勤状态"];
            if (string.IsNullOrEmpty(studentNumber)) continue;
            if (!studentNumberMap.TryGetValue(studentNumber, out var record)) continue;
            if (statusMap.TryGetValue(statusText, out var status))
            {
                record.Status = status;
                updated++;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { Updated = updated });
    }

    [HttpGet("sheets/{id:guid}/export.xlsx")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> Export(Guid id, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var sheetData = await db.AttendanceSheets.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.TeachingTaskId,
                x.Name,
                x.AttendanceDate,
                TaskNumber = x.TeachingTask!.TaskNumber,
                CourseName = x.TeachingTask.Course!.Name,
                Records = x.Records
                    .Where(r => !counselorOnly ||
                        r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId)
                    .OrderBy(r => r.Student!.StudentNumber)
                    .Select(r => new
                    {
                        r.Student!.StudentNumber,
                        r.Student.Name,
                        ClassName = r.Student.AdministrativeClass!.Name,
                        r.Status,
                        r.Notes
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheetData is null) return NotFound();
        if (!await AccessibleTasks().AsNoTracking()
                .AnyAsync(x => x.Id == sheetData.TeachingTaskId, cancellationToken))
            return NotFound();

        var statusLabels = new Dictionary<AttendanceStatus, string>
        {
            [AttendanceStatus.Present] = SharedResourceText.Get("Attendance.Status.Present"),
            [AttendanceStatus.Absent] = SharedResourceText.Get("Attendance.Status.Absent"),
            [AttendanceStatus.Late] = SharedResourceText.Get("Attendance.Status.Late"),
            [AttendanceStatus.Leave] = SharedResourceText.Get("Attendance.Status.Leave"),
            [AttendanceStatus.Excused] = SharedResourceText.Get("Attendance.Status.Excused")
        };
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("Exports.FileNames.AttendanceSheet"),
            TabularExport.LocalizeHeaders("StudentNumber", "Name", "Class", "AttendanceStatus", "Notes"),
            sheetData.Records.Select(r => new List<object?>
            {
                r.StudentNumber, r.Name, r.ClassName,
                statusLabels.GetValueOrDefault(r.Status, SharedResourceText.Get("Attendance.Status.Present")), r.Notes
            }).ToList<IReadOnlyList<object?>>(), validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AttendanceSheet"), ".xlsx", sheetData.TaskNumber, sheetData.AttendanceDate.ToString("yyyyMMdd")));
    }

    [HttpGet("tasks/{teachingTaskId:guid}/statistics")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetTaskStatistics(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var statistics = await LoadTaskStatisticsAsync(
            teachingTaskId,
            cancellationToken);
        return statistics is null ? NotFound() : Ok(statistics);
    }

    [HttpGet("tasks/{teachingTaskId:guid}/statistics.xlsx")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportTaskStatistics(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var statistics = await LoadTaskStatisticsAsync(
            teachingTaskId,
            cancellationToken);
        if (statistics is null) return NotFound();

        var bytes = CreateStatisticsWorkbook(statistics);
        return File(
            bytes,
            ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.CourseAttendanceStatistics"), ".xlsx", statistics.Course.TaskNumber));
    }

    [HttpPost("sheets/{id:guid}/submit")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> Submit(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanManageSheet(sheet)) return Forbid();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Attendance.Sheet.AlreadySubmitted"));
        sheet.Status = AttendanceSheetStatus.Submitted;
        sheet.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("sheets/{id:guid}/close-check-in")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> CloseCheckIn(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanManageSheet(sheet)) return Forbid();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Attendance.Sheet.SubmittedCheckInEnded"));
        if (sheet.CheckInMethod == AttendanceCheckInMethod.Manual)
            return ConflictProblem(SharedResourceText.Get("Attendance.Sheet.NoOnlineCheckIn"));

        var now = DateTime.UtcNow;
        if (sheet.CheckInEndsAt is null || sheet.CheckInEndsAt > now)
            sheet.CheckInEndsAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("sheets/{id:guid}/qr-challenge")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetQrChallenge(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanManageSheet(sheet)) return Forbid();
        if (sheet.CheckInMethod != AttendanceCheckInMethod.QrCode ||
            string.IsNullOrWhiteSpace(sheet.CheckInToken))
            return ConflictProblem(SharedResourceText.Get("Attendance.Sheet.NotQrCheckIn"));

        var now = DateTime.UtcNow;
        if (!IsCheckInOpen(
                sheet.Status,
                sheet.CheckInMethod,
                sheet.CheckInStartsAt,
                sheet.CheckInEndsAt,
                now))
            return ConflictProblem(SharedResourceText.Get("Attendance.CheckIn.NotOpen"));

        var challenge = AttendanceCheckInChallenge.Create(
            sheet.Id,
            sheet.CheckInToken,
            now);
        return Ok(challenge);
    }

    // ═══════════════ Student endpoints ═══════════════

    [HttpGet("check-in-info")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetCheckInInfo(
        [FromQuery, MaxLength(64)] string token,
        CancellationToken cancellationToken)
    {
        var studentId = await GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));
        if (string.IsNullOrWhiteSpace(token))
            return NotFound();
        if (!AttendanceCheckInChallenge.TryReadSheetId(token, out var sheetId))
            return NotFound();

        var activity = await db.AttendanceRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == studentId.Value &&
                x.AttendanceSheetId == sheetId)
            .Select(x => new
            {
                SheetId = x.AttendanceSheetId,
                SheetName = x.AttendanceSheet!.Name,
                x.AttendanceSheet.AttendanceDate,
                x.AttendanceSheet.Status,
                x.AttendanceSheet.CheckInMethod,
                x.AttendanceSheet.CheckInStartsAt,
                x.AttendanceSheet.CheckInEndsAt,
                x.AttendanceSheet.CheckInToken,
                CourseCode = x.AttendanceSheet.TeachingTask!.Course!.Code,
                CourseName = x.AttendanceSheet.TeachingTask.Course.Name,
                TaskNumber = x.AttendanceSheet.TeachingTask.TaskNumber,
                x.CheckInAt
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (activity is null) return NotFound();

        var now = DateTime.UtcNow;
        if (activity.CheckInMethod != AttendanceCheckInMethod.QrCode ||
            !AttendanceCheckInChallenge.IsValid(
                token,
                activity.SheetId,
                activity.CheckInToken,
                now))
            return NotFound();
        return Ok(new
        {
            activity.SheetId,
            activity.SheetName,
            activity.AttendanceDate,
            activity.CheckInMethod,
            activity.CheckInStartsAt,
            activity.CheckInEndsAt,
            activity.CourseCode,
            activity.CourseName,
            activity.TaskNumber,
            activity.CheckInAt,
            IsOpen = IsCheckInOpen(
                activity.Status,
                activity.CheckInMethod,
                activity.CheckInStartsAt,
                activity.CheckInEndsAt,
                now)
        });
    }

    [HttpGet("open-check-ins")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetOpenCheckIns(
        CancellationToken cancellationToken)
    {
        var studentId = await GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));

        var now = DateTime.UtcNow;
        return Ok(await db.AttendanceRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == studentId.Value &&
                x.AttendanceSheet!.Status == AttendanceSheetStatus.Draft &&
                x.AttendanceSheet.TeachingTask!.Status == TeachingTaskStatus.Published &&
                x.AttendanceSheet.CheckInMethod == AttendanceCheckInMethod.Location &&
                x.AttendanceSheet.CheckInStartsAt <= now &&
                x.AttendanceSheet.CheckInEndsAt >= now)
            .OrderBy(x => x.AttendanceSheet!.CheckInEndsAt)
            .Select(x => new
            {
                SheetId = x.AttendanceSheetId,
                SheetName = x.AttendanceSheet!.Name,
                x.AttendanceSheet.AttendanceDate,
                x.AttendanceSheet.CheckInMethod,
                x.AttendanceSheet.CheckInStartsAt,
                x.AttendanceSheet.CheckInEndsAt,
                x.AttendanceSheet.LocationRadiusMeters,
                CourseCode = x.AttendanceSheet.TeachingTask!.Course!.Code,
                CourseName = x.AttendanceSheet.TeachingTask.Course.Name,
                TaskNumber = x.AttendanceSheet.TeachingTask.TaskNumber,
                x.CheckInAt
            })
            .ToListAsync(cancellationToken));
    }

    [HttpPost("check-in")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> CheckIn(
        AttendanceCheckInRequest request,
        CancellationToken cancellationToken)
    {
        var studentId = await GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));

        var source = db.AttendanceRecords
            .Include(x => x.AttendanceSheet)
            .ThenInclude(x => x!.TeachingTask)
            .Where(x => x.StudentId == studentId.Value);
        if (!string.IsNullOrWhiteSpace(request.Token))
        {
            if (!AttendanceCheckInChallenge.TryReadSheetId(
                    request.Token.Trim(),
                    out var tokenSheetId))
                return NotFound();
            source = source.Where(x => x.AttendanceSheetId == tokenSheetId);
        }
        else if (request.AttendanceSheetId.HasValue)
        {
            source = source.Where(x =>
                x.AttendanceSheetId == request.AttendanceSheetId.Value);
        }
        else
        {
            return ConflictProblem(SharedResourceText.Get("Attendance.CheckIn.ActivityMissing"));
        }

        var record = await source.FirstOrDefaultAsync(cancellationToken);
        if (record?.AttendanceSheet is null) return NotFound();
        var sheet = record.AttendanceSheet;
        if (!IsTaskOperable(sheet.TeachingTask!))
            return ConflictProblem(SharedResourceText.Get("Attendance.Task.ArchivedCheckInStopped"));
        var now = DateTime.UtcNow;

        async Task<ActionResult> RejectAttemptAsync(
            string failureCode,
            string detail,
            double? distanceMeters = null)
        {
            await AddCheckInAttemptAsync(
                sheet,
                studentId.Value,
                request,
                false,
                failureCode,
                distanceMeters,
                now,
                cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return ConflictProblem(detail);
        }

        if (sheet.CheckInMethod == AttendanceCheckInMethod.QrCode &&
            !AttendanceCheckInChallenge.IsValid(
                request.Token,
                sheet.Id,
                sheet.CheckInToken,
                now))
            return await RejectAttemptAsync(
                "InvalidQrChallenge",
                SharedResourceText.Get("Attendance.CheckIn.InvalidQrCode"));
        if (!IsCheckInOpen(
                sheet.Status,
                sheet.CheckInMethod,
                sheet.CheckInStartsAt,
                sheet.CheckInEndsAt,
                now))
            return await RejectAttemptAsync(
                "CheckInClosed",
                SharedResourceText.Get(localizer, "Attendance.CheckIn.NotOpen"));
        if (sheet.CheckInMethod == AttendanceCheckInMethod.Manual)
            return await RejectAttemptAsync(
                "ManualSheet",
                SharedResourceText.Get("Attendance.CheckIn.OnlineCheckInUnavailable"));
        if (record.CheckInAt.HasValue)
        {
            await AddCheckInAttemptAsync(
                sheet,
                studentId.Value,
                request,
                true,
                null,
                record.CheckInDistanceMeters,
                now,
                cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Ok(new
            {
                AlreadyCheckedIn = true,
                record.CheckInAt,
                record.CheckInDistanceMeters
            });
        }

        double? distanceMeters = null;
        if (sheet.CheckInMethod == AttendanceCheckInMethod.Location)
        {
            if (request.Latitude is < -90 or > 90 ||
                request.Longitude is < -180 or > 180 ||
                request.Latitude is null ||
                request.Longitude is null)
                return await RejectAttemptAsync(
                    "InvalidLocation",
                    SharedResourceText.Get("Attendance.CheckIn.LocationMissing"));
            if (sheet.TargetLatitude is null ||
                sheet.TargetLongitude is null ||
                sheet.LocationRadiusMeters is null)
                return await RejectAttemptAsync(
                    "LocationNotConfigured",
                    SharedResourceText.Get("Attendance.CheckIn.LocationRangeMissing"));
            var maximumAllowedAccuracyMeters = Math.Min(
                100d,
                sheet.LocationRadiusMeters.Value);
            if (request.AccuracyMeters is null ||
                !double.IsFinite(request.AccuracyMeters.Value) ||
                request.AccuracyMeters <= 0 ||
                request.AccuracyMeters > maximumAllowedAccuracyMeters)
            {
                return await RejectAttemptAsync(
                    "InsufficientAccuracy",
                    SharedResourceText.Get("Attendance.CheckIn.LocationAccuracy", Math.Round(maximumAllowedAccuracyMeters)));
            }

            distanceMeters = CalculateDistanceMeters(
                (double)sheet.TargetLatitude.Value,
                (double)sheet.TargetLongitude.Value,
                (double)request.Latitude.Value,
                (double)request.Longitude.Value);
            if (distanceMeters > sheet.LocationRadiusMeters.Value)
            {
                return await RejectAttemptAsync(
                    "OutsideGeofence",
                    SharedResourceText.Get("Attendance.CheckIn.OutsideRadius", Math.Round(distanceMeters.Value), sheet.LocationRadiusMeters.Value),
                    distanceMeters);
            }
        }

        record.Status = AttendanceStatus.Present;
        record.CheckInAt = now;
        record.CheckedInMethod = sheet.CheckInMethod;
        record.CheckInLatitude = sheet.CheckInMethod == AttendanceCheckInMethod.Location
            ? request.Latitude
            : null;
        record.CheckInLongitude = sheet.CheckInMethod == AttendanceCheckInMethod.Location
            ? request.Longitude
            : null;
        record.CheckInAccuracyMeters = sheet.CheckInMethod == AttendanceCheckInMethod.Location
            ? request.AccuracyMeters
            : null;
        record.CheckInDistanceMeters = distanceMeters;
        await AddCheckInAttemptAsync(
            sheet,
            studentId.Value,
            request,
            true,
            null,
            distanceMeters,
            now,
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return Ok(new
        {
            AlreadyCheckedIn = false,
            record.CheckInAt,
            record.CheckInDistanceMeters
        });
    }

    [HttpGet("my-records")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyRecords(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));

        var source = db.AttendanceRecords.AsNoTracking()
            .Where(r => r.StudentId == studentId.Value &&
                        r.AttendanceSheet!.Status == AttendanceSheetStatus.Submitted);
        if (academicTermId.HasValue)
            source = source.Where(r =>
                r.AttendanceSheet!.TeachingTask!.AcademicTermId == academicTermId);

        return Ok(await source
            .OrderByDescending(r => r.AttendanceSheet!.AttendanceDate)
            .Select(r => new
            {
                r.AttendanceSheetId,
                r.AttendanceSheet!.TeachingTaskId,
                SheetName = r.AttendanceSheet!.Name,
                r.AttendanceSheet.AttendanceDate,
                TaskNumber = r.AttendanceSheet.TeachingTask!.TaskNumber,
                CourseCode = r.AttendanceSheet.TeachingTask.Course!.Code,
                CourseName = r.AttendanceSheet.TeachingTask.Course.Name,
                TeacherNames = r.AttendanceSheet.TeachingTask.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name),
                r.Status,
                r.Notes,
                r.AppealStatus,
                r.AppealReason,
                r.AppealSubmittedAt,
                r.AppealReviewComment,
                r.AppealReviewedAt
            })
            .ToListAsync(cancellationToken));
    }

    [HttpPost("records/appeal")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("AttendanceAppeal")]
    public async Task<ActionResult> SubmitAppeal(
        AttendanceAppealRequest request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));

        var record = await db.AttendanceRecords
            .Include(r => r.AttendanceSheet)
            .ThenInclude(s => s!.TeachingTask)
            .FirstOrDefaultAsync(r =>
                r.AttendanceSheetId == request.AttendanceSheetId &&
                r.StudentId == studentId.Value,
                cancellationToken);
        if (record is null) return NotFound();
        if (!IsTaskOperable(record.AttendanceSheet!.TeachingTask!))
            return ConflictProblem(SharedResourceText.Get("Attendance.Appeal.TaskArchived"));
        if (record.AppealStatus == AttendanceAppealStatus.Pending)
            return ConflictProblem(SharedResourceText.Get("Attendance.Appeal.AlreadyPending"));
        if (record.AppealStatus == AttendanceAppealStatus.Approved)
            return ConflictProblem(SharedResourceText.Get("Attendance.Appeal.AlreadyApproved"));

        record.AppealStatus = AttendanceAppealStatus.Pending;
        record.AppealReason = request.Reason.Trim();
        record.AppealSubmittedAt = DateTime.UtcNow;
        record.AppealReviewComment = null;
        record.AppealReviewedAt = null;
        record.AppealReviewedByUserId = null;
        await db.SaveChangesAsync(cancellationToken);

        // Notify the course teacher
        var teacherUserIds = await db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == record.AttendanceSheet!.TeachingTaskId)
            .Select(x => x.Teacher!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .ToListAsync(cancellationToken);
        if (teacherUserIds.Count > 0)
        {
            var studentName = await db.Students
                .Where(s => s.Id == studentId.Value)
                .Select(s => s.Name)
                .FirstOrDefaultAsync(cancellationToken);
            var courseName = record.AttendanceSheet!.TeachingTask?.Course?.Name ?? "";
            await NotificationService.SendToUserIdsAsync(db, teacherUserIds,
                NotificationText.Resource("Notifications.Templates.Attendance.AppealPending"),
                NotificationText.Resource("Notifications.Templates.Attendance.AppealPendingDetail", studentName, courseName),
                $"/approvals?tab=pending&type=AttendanceAppeal&id={record.StudentId}&secondaryId={record.AttendanceSheetId}", cancellationToken,
                NotificationCategory.Attendance);
        }

        return NoContent();
    }

    // ═══════════════ Counselor endpoints ═══════════════

    [HttpGet("counselor-records")]
    [Authorize(Roles = SystemRoles.Counselor)]
    public async Task<ActionResult> GetCounselorRecords(
        Guid? academicTermId,
        Guid? classId,
        bool? withAppeal,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var classIds = await db.AdministrativeClasses
            .Where(c => c.CounselorUserId == userId)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);
        if (classIds.Count == 0)
            return ConflictProblem(SharedResourceText.Get("Attendance.Counselor.NoClassesLinked"));

        if (classId.HasValue && !classIds.Contains(classId.Value))
            return ConflictProblem(SharedResourceText.Get("Attendance.Counselor.NotAssignedToClass"));

        var targetClassIds = classId.HasValue
            ? [classId.Value]
            : classIds;

        var source = db.AttendanceRecords.AsNoTracking()
            .Where(r =>
                r.AttendanceSheet!.Status == AttendanceSheetStatus.Submitted)
            .WhereIn(targetClassIds, r => r.Student!.AdministrativeClassId);
        if (academicTermId.HasValue)
            source = source.Where(r =>
                r.AttendanceSheet!.TeachingTask!.AcademicTermId == academicTermId);
        if (withAppeal == true)
            source = source.Where(r => r.AppealStatus == AttendanceAppealStatus.Pending);

        return Ok(await source
            .OrderByDescending(r => r.AttendanceSheet!.AttendanceDate)
            .Select(r => new
            {
                r.AttendanceSheetId,
                SheetName = r.AttendanceSheet!.Name,
                r.AttendanceSheet.AttendanceDate,
                TaskNumber = r.AttendanceSheet.TeachingTask!.TaskNumber,
                CourseCode = r.AttendanceSheet.TeachingTask.Course!.Code,
                CourseName = r.AttendanceSheet.TeachingTask.Course.Name,
                StudentNumber = r.Student!.StudentNumber,
                StudentName = r.Student.Name,
                ClassName = r.Student.AdministrativeClass!.Name,
                r.Status,
                r.Notes,
                r.AppealStatus,
                r.AppealReason,
                r.AppealSubmittedAt,
                r.AppealReviewComment
            })
            .ToListAsync(cancellationToken));
    }

    [HttpPost("appeals/{attendanceSheetId:guid}/{studentId:guid}/review")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> ReviewAppeal(
        Guid attendanceSheetId,
        Guid studentId,
        AttendanceAppealReviewRequest request,
        CancellationToken cancellationToken)
    {
        var record = await db.AttendanceRecords
            .Include(r => r.AttendanceSheet)
            .ThenInclude(s => s!.TeachingTask)
            .ThenInclude(t => t!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(r =>
                r.AttendanceSheetId == attendanceSheetId &&
                r.StudentId == studentId,
                cancellationToken);
        if (record is null) return NotFound();
        if (!CanManageSheet(record.AttendanceSheet!))
            return Forbid();
        if (record.AppealStatus != AttendanceAppealStatus.Pending)
            return ConflictProblem(SharedResourceText.Get("Attendance.Appeal.NotPending"));

        record.AppealStatus = request.Approve
            ? AttendanceAppealStatus.Approved
            : AttendanceAppealStatus.Rejected;
        record.AppealReviewComment = request.Comment?.Trim();
        record.AppealReviewedAt = DateTime.UtcNow;
        record.AppealReviewedByUserId = currentUserDataScope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "AttendanceAppeal", ApprovalId = record.StudentId, SecondaryId = record.AttendanceSheetId, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = record.AppealReviewedAt.Value, Approved = request.Approve, Comment = record.AppealReviewComment });

        // Update record status on approved appeal
        if (request.Approve)
            record.Status = AttendanceStatus.Excused;

        await db.SaveChangesAsync(cancellationToken);

        // Notify student
        var studentUserId = await db.Students
            .Where(s => s.Id == studentId)
            .Select(s => s.UserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (studentUserId.HasValue)
        {
            var result = request.Approve ? NotificationText.Resource("Notifications.Templates.Attendance.OutcomeApproved") : NotificationText.Resource("Notifications.Templates.Attendance.OutcomeRejected");
            await NotificationService.SendAsync(db, studentUserId.Value,
                NotificationText.Resource("Notifications.Templates.Attendance.AppealOutcome", result),
                request.Comment is not null
                    ? NotificationText.Resource("Notifications.Templates.Attendance.AppealOutcomeDetailWithComment", result, request.Comment)
                    : NotificationText.Resource("Notifications.Templates.Attendance.AppealOutcomeDetail", result),
                null, cancellationToken, NotificationCategory.Attendance);
        }

        return NoContent();
    }

    [HttpDelete("sheets/{id:guid}")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanManageSheet(sheet)) return Forbid();
        db.AttendanceSheets.Remove(sheet);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("sheets/{id:guid}/period-count")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> SetPeriodCount(Guid id, AttendancePeriodCountRequest request, CancellationToken ct)
    {
        var sheet = await db.AttendanceSheets.Include(x => x.TeachingTask).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (sheet is null || !await AccessibleTasks().AnyAsync(x => x.Id == sheet.TeachingTaskId, ct)) return NotFound();
        if (!await CanManageTaskAsync(sheet.TeachingTaskId, ct)) return Forbid();
        sheet.PeriodCount = request.PeriodCount;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("tasks/{taskId:guid}/exam-eligibility")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetExamEligibility(Guid taskId, CancellationToken ct)
    {
        var task = await AccessibleTasks().AsNoTracking().Where(x => x.Id == taskId)
            .Select(x => new { x.Id, x.Course!.TotalHours }).FirstOrDefaultAsync(ct);
        if (task is null) return NotFound();
        if (!await CanManageTaskAsync(taskId, ct)) return Forbid();
        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(db, [taskId], ct);
        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.AttendanceSheet!.TeachingTaskId == taskId && x.AttendanceSheet.Status == AttendanceSheetStatus.Submitted)
            .Select(x => new { x.StudentId, x.Status, x.AttendanceSheet!.PeriodCount }).ToListAsync(ct);
        var totals = records.GroupBy(x => x.StudentId).ToDictionary(group => group.Key, group => new
        {
            Absent = group.Where(x => x.Status == AttendanceStatus.Absent).Sum(x => x.PeriodCount),
            Leave = group.Where(x => x.Status == AttendanceStatus.Leave).Sum(x => x.PeriodCount)
        });
        var decisions = await db.ExamEligibilityDecisions.AsNoTracking().Where(x => x.TeachingTaskId == taskId)
            .ToDictionaryAsync(x => x.StudentId, ct);
        return Ok(roster.Select(student => {
            totals.TryGetValue(student.StudentId, out var total);
            var absent = total?.Absent ?? 0;
            var leave = total?.Leave ?? 0;
            decisions.TryGetValue(student.StudentId, out var decision);
            return new { student.StudentId, student.StudentNumber, student.Name, student.ClassName, AbsentPeriods = absent,
                LeavePeriods = leave, TotalHours = task.TotalHours, EligibleForReview = absent > 3 || (task.TotalHours > 0 && leave * 3 > task.TotalHours * 2),
                Cancelled = (bool?)decision?.Cancelled, decision?.Comment, decision?.ReviewedAt };
        }));
    }

    [HttpPut("tasks/{taskId:guid}/exam-eligibility/{studentId:guid}")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> ReviewExamEligibility(Guid taskId, Guid studentId, ExamEligibilityReviewRequest request, CancellationToken ct)
    {
        var task = await AccessibleTasks().AsNoTracking().Where(x => x.Id == taskId)
            .Select(x => new { x.Id, x.Course!.TotalHours }).FirstOrDefaultAsync(ct);
        if (task is null) return NotFound();
        if (!await CanManageTaskAsync(taskId, ct)) return Forbid();
        if (!await TeachingTaskRosterQuery.ForTask(db, taskId).AnyAsync(x => x.Id == studentId, ct)) return NotFound();
        var records = await db.AttendanceRecords.AsNoTracking().Where(x => x.StudentId == studentId &&
            x.AttendanceSheet!.TeachingTaskId == taskId && x.AttendanceSheet.Status == AttendanceSheetStatus.Submitted)
            .Select(x => new { x.Status, x.AttendanceSheet!.PeriodCount }).ToListAsync(ct);
        var absent = records.Where(x => x.Status == AttendanceStatus.Absent).Sum(x => x.PeriodCount);
        var leave = records.Where(x => x.Status == AttendanceStatus.Leave).Sum(x => x.PeriodCount);
        if (request.Cancelled && !(absent > 3 || (task.TotalHours > 0 && leave * 3 > task.TotalHours * 2)))
            return ConflictProblem(SharedResourceText.Get("Attendance.Messages.DisqualificationCriteriaNotMet"));
        if (request.Cancelled && await db.MakeupExamEnrollments.AnyAsync(x => x.StudentId == studentId && x.MakeupExamSession!.TeachingTaskId == taskId && x.MakeupExamSession.MakeupExamPlan!.Status != MakeupExamPlanStatus.Archived, ct))
            return ConflictProblem(SharedResourceText.Get("Attendance.Messages.MakeupExamAlreadyScheduled"));
        if (request.Cancelled && await db.GradeRecords.AnyAsync(x => x.StudentId == studentId &&
            x.GradeSheet!.TeachingTaskId == taskId && (x.PublishedAt != null || x.GradeSheet.Status != GradeSheetStatus.Draft && x.GradeSheet.Status != GradeSheetStatus.Returned || x.ScoreSubmissions.Any()), ct))
            return ConflictProblem(SharedResourceText.Get("Attendance.Messages.SubmittedGradeBlocksDisqualification"));
        var decision = await db.ExamEligibilityDecisions.FindAsync([taskId, studentId], ct);
        if (decision is null) { decision = new ExamEligibilityDecision { TeachingTaskId = taskId, StudentId = studentId }; db.ExamEligibilityDecisions.Add(decision); }
        var grade = await db.GradeRecords.Include(x => x.ItemScores).Include(x => x.GradeSheet).ThenInclude(x => x!.Items)
            .FirstOrDefaultAsync(x => x.StudentId == studentId && x.GradeSheet!.TeachingTaskId == taskId, ct);
        if (grade is not null)
        {
            if (grade.GradeSheet!.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned) ||
                await db.Set<GradeScoreSubmission>().AnyAsync(x => x.GradeRecordId == grade.Id, ct))
                return ConflictProblem(SharedResourceText.Get("Attendance.Messages.SubmittedGradeBlocksEligibilityChange"));
            if (request.Cancelled)
            {
                if (grade.ExamStatus != GradeExamStatus.Disqualified)
                {
                    decision.PreviousExamStatus = grade.ExamStatus;
                    decision.PreviousGradeResult = grade.Result;
                }
                grade.ExamStatus = GradeExamStatus.Disqualified;
                grade.TotalScore = null; grade.GradePoint = null; grade.IsPassed = null; grade.Result = null;
            }
            else if (grade.ExamStatus == GradeExamStatus.Disqualified)
            {
                var previous = decision.PreviousExamStatus;
                if (previous is null)
                {
                    var exemption = await db.CourseExemptions.AsNoTracking().Where(x => x.StudentId == studentId && x.TeachingTaskId == taskId && x.Status == ApprovalStatus.Approved).OrderByDescending(x => x.ReviewedAt).Select(x => x.ReviewedAt).FirstOrDefaultAsync(ct);
                    var deferred = await db.DeferredExams.AsNoTracking().Where(x => x.StudentId == studentId && x.TeachingTaskId == taskId && x.Status == ApprovalStatus.Approved).OrderByDescending(x => x.ReviewedAt).Select(x => x.ReviewedAt).FirstOrDefaultAsync(ct);
                    previous = exemption.HasValue && (!deferred.HasValue || exemption >= deferred) ? GradeExamStatus.Exempt : deferred.HasValue ? GradeExamStatus.Deferred : GradeExamStatus.Normal;
                }
                grade.ExamStatus = previous.Value;
                grade.Result = decision.PreviousGradeResult;
                grade.TotalScore = GradeCalculator.CalculateTotal(grade.RegularScore, grade.FinalScore, grade.ItemScores.ToList(), grade.GradeSheet.RegularWeight, grade.GradeSheet.FinalWeight, grade.GradeSheet.Items.ToList(), grade.ExamStatus);
                grade.IsPassed = GradeCalculator.CalculatePassed(grade.GradeSheet.EvaluationMethod, grade.TotalScore, grade.Result);
                grade.GradePoint = GradeCalculator.CalculateGradePoint(grade.GradeSheet.EvaluationMethod, grade.TotalScore, grade.Result);
            }
        }
        decision.Cancelled = request.Cancelled;
        decision.Comment = Normalize(request.Comment);
        decision.ReviewedByUserId = currentUserDataScope.Current.UserId;
        decision.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private IQueryable<TeachingTask> AccessibleTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x => x.Course!.CollegeId == scope.RestrictedCollegeId);
        if (scope.IsInRole(SystemRoles.Counselor))
        {
            return source.Where(task =>
                task.Classes.Any(item =>
                    item.AdministrativeClass!.CounselorUserId == scope.UserId) ||
                db.CourseEnrollments.Any(enrollment =>
                    enrollment.CourseSelectionOffering!.TeachingTaskId == task.Id &&
                    enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                    enrollment.Student!.AdministrativeClass!.CounselorUserId == scope.UserId));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
            return source.Where(x =>
                x.Teachers.Any(item => item.Teacher!.UserId == scope.UserId));
        return source.Where(_ => false);
    }

    private bool CanManageSheet(AttendanceSheet sheet) =>
        IsTaskOperable(sheet.TeachingTask!) &&
        (currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin) ||
        sheet.TeachingTask!.Teachers.Any(x =>
            x.Teacher?.UserId == currentUserDataScope.Current.UserId));

    private static bool IsTaskOperable(TeachingTask task) =>
        task.Status == TeachingTaskStatus.Published;

    private async Task<bool> CanManageTaskAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        if (scope.IsInRole(SystemRoles.SuperAdmin) ||
            scope.IsInRole(SystemRoles.AcademicAdmin))
            return true;

        return await db.TeachingTaskTeachers.AsNoTracking()
            .AnyAsync(
                x => x.TeachingTaskId == teachingTaskId &&
                     x.Teacher!.UserId == scope.UserId,
            cancellationToken);
    }

    private async Task<Guid?> GetCurrentStudentIdAsync(
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        return await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task AddCheckInAttemptAsync(
        AttendanceSheet sheet,
        Guid studentId,
        AttendanceCheckInRequest request,
        bool isSuccessful,
        string? failureCode,
        double? distanceMeters,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var deviceIdentifierHash = HashDeviceIdentifier(request.DeviceId);
        var riskFlags = new HashSet<string>(StringComparer.Ordinal);
        if (deviceIdentifierHash is null)
        {
            riskFlags.Add("MissingDeviceId");
        }
        else if (await db.AttendanceCheckInAttempts.AsNoTracking().AnyAsync(
                     x =>
                         x.IsSuccessful &&
                         x.StudentId != studentId &&
                         x.DeviceIdentifierHash == deviceIdentifierHash &&
                         x.CreatedAt >= now.AddHours(-24),
                     cancellationToken))
        {
            riskFlags.Add("SharedDevice");
        }

        var recentAttemptCount = await db.AttendanceCheckInAttempts.AsNoTracking()
            .CountAsync(
                x => x.StudentId == studentId &&
                     x.CreatedAt >= now.AddMinutes(-2),
                cancellationToken);
        if (recentAttemptCount >= 5)
            riskFlags.Add("HighFrequency");

        if (!isSuccessful)
        {
            var recentFailureCount = await db.AttendanceCheckInAttempts.AsNoTracking()
                .CountAsync(
                    x => x.StudentId == studentId &&
                         !x.IsSuccessful &&
                         x.CreatedAt >= now.AddMinutes(-5),
                    cancellationToken);
            if (recentFailureCount >= 2)
                riskFlags.Add("RepeatedFailures");
        }

        var context = ControllerContext.HttpContext;
        db.AttendanceCheckInAttempts.Add(new AttendanceCheckInAttempt
        {
            AttendanceSheetId = sheet.Id,
            StudentId = studentId,
            CheckInMethod = sheet.CheckInMethod,
            IsSuccessful = isSuccessful,
            FailureCode = failureCode,
            DeviceIdentifierHash = deviceIdentifierHash,
            DevicePlatform = Limit(Normalize(request.DevicePlatform), 32),
            IpAddress = Limit(
                context?.Connection.RemoteIpAddress?.ToString(),
                64),
            UserAgent = Limit(
                context?.Request.Headers.UserAgent.ToString(),
                500),
            RiskFlags = riskFlags.Count == 0
                ? null
                : string.Join(',', riskFlags.OrderBy(x => x)),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            AccuracyMeters = request.AccuracyMeters,
            DistanceMeters = distanceMeters,
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    private static string? HashDeviceIdentifier(string? deviceId)
    {
        var normalized = Normalize(deviceId)?.ToLowerInvariant();
        return normalized is null
            ? null
            : Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private static IEnumerable<string> ParseRiskFlags(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);

    private static string? Limit(string? value, int maximumLength) =>
        value is null || value.Length <= maximumLength
            ? value
            : value[..maximumLength];

    private static bool IsCheckInOpen(
        AttendanceSheetStatus status,
        AttendanceCheckInMethod method,
        DateTime? startsAt,
        DateTime? endsAt,
        DateTime now) =>
        status == AttendanceSheetStatus.Draft &&
        method != AttendanceCheckInMethod.Manual &&
        startsAt.HasValue &&
        endsAt.HasValue &&
        startsAt.Value <= now &&
        endsAt.Value >= now;

    internal static double CalculateDistanceMeters(
        double latitude1,
        double longitude1,
        double latitude2,
        double longitude2)
    {
        const double earthRadiusMeters = 6_371_000;
        var latitudeDelta = DegreesToRadians(latitude2 - latitude1);
        var longitudeDelta = DegreesToRadians(longitude2 - longitude1);
        var startLatitude = DegreesToRadians(latitude1);
        var endLatitude = DegreesToRadians(latitude2);
        var haversine =
            Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2) +
            Math.Cos(startLatitude) * Math.Cos(endLatitude) *
            Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2);
        return earthRadiusMeters * 2 *
               Math.Atan2(Math.Sqrt(haversine), Math.Sqrt(1 - haversine));
    }

    private static double DegreesToRadians(double degrees) =>
        degrees * Math.PI / 180;

    private async Task<AttendanceCourseStatistics?> LoadTaskStatisticsAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var course = await AccessibleTasks().AsNoTracking()
            .Where(x => x.Id == teachingTaskId)
            .Select(x => new AttendanceStatisticsCourse(
                x.Id,
                x.TaskNumber,
                x.Name,
                x.Course!.Code,
                x.Course.Name,
                x.AcademicTerm!.Name))
            .FirstOrDefaultAsync(cancellationToken);
        if (course is null) return null;

        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var roster = TeachingTaskRosterQuery.ForTask(db, teachingTaskId).AsNoTracking();
        if (counselorOnly)
            roster = roster.Where(x =>
                x.AdministrativeClass!.CounselorUserId == scope.UserId);
        var enrolledStudents = await roster
            .Select(x => new AttendanceStatisticsStudentIdentity(
                x.Id,
                x.StudentNumber,
                x.Name,
                x.AdministrativeClass!.Name))
            .ToListAsync(cancellationToken);

        var submittedSheets = await db.AttendanceSheets.AsNoTracking()
            .Where(x =>
                x.TeachingTaskId == teachingTaskId &&
                x.Status == AttendanceSheetStatus.Submitted)
            .OrderBy(x => x.AttendanceDate)
            .ThenBy(x => x.Name)
            .Select(x => new AttendanceStatisticsSheet(
                x.Id,
                x.Name,
                x.AttendanceDate))
            .ToListAsync(cancellationToken);

        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(x =>
                x.AttendanceSheet!.TeachingTaskId == teachingTaskId &&
                x.AttendanceSheet.Status == AttendanceSheetStatus.Submitted &&
                (!counselorOnly ||
                 x.Student!.AdministrativeClass!.CounselorUserId == scope.UserId))
            .Select(x => new AttendanceStatisticsRecord(
                x.AttendanceSheetId,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                x.Student.AdministrativeClass!.Name,
                x.Status))
            .ToListAsync(cancellationToken);

        var identities = enrolledStudents
            .Concat(records.Select(x => new AttendanceStatisticsStudentIdentity(
                x.StudentId,
                x.StudentNumber,
                x.StudentName,
                x.ClassName)))
            .GroupBy(x => x.StudentId)
            .Select(x => x.First())
            .ToList();

        var recordsByStudent = records
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var students = identities.Select(identity =>
        {
            var studentRecords = recordsByStudent.GetValueOrDefault(identity.StudentId) ?? [];
            var present = studentRecords.Count(x => x.Status == AttendanceStatus.Present);
            var absent = studentRecords.Count(x => x.Status == AttendanceStatus.Absent);
            var late = studentRecords.Count(x => x.Status == AttendanceStatus.Late);
            var leave = studentRecords.Count(x => x.Status == AttendanceStatus.Leave);
            var excused = studentRecords.Count(x => x.Status == AttendanceStatus.Excused);
            var required = studentRecords.Count - excused;
            return new AttendanceStudentStatistics(
                identity.StudentId,
                identity.StudentNumber,
                identity.StudentName,
                identity.ClassName,
                studentRecords.Count,
                required,
                present,
                absent,
                late,
                leave,
                excused,
                CalculateAttendanceRate(present, late, required));
        })
        .OrderBy(x => x.AttendanceRate ?? decimal.MaxValue)
        .ThenBy(x => x.StudentNumber)
        .ToList();

        var recordsBySheet = records
            .GroupBy(x => x.AttendanceSheetId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var sessions = submittedSheets.Select(sheet =>
        {
            var sheetRecords = recordsBySheet.GetValueOrDefault(sheet.Id) ?? [];
            var present = sheetRecords.Count(x => x.Status == AttendanceStatus.Present);
            var absent = sheetRecords.Count(x => x.Status == AttendanceStatus.Absent);
            var late = sheetRecords.Count(x => x.Status == AttendanceStatus.Late);
            var leave = sheetRecords.Count(x => x.Status == AttendanceStatus.Leave);
            var excused = sheetRecords.Count(x => x.Status == AttendanceStatus.Excused);
            var required = sheetRecords.Count - excused;
            return new AttendanceSessionStatistics(
                sheet.Id,
                sheet.Name,
                sheet.AttendanceDate,
                sheetRecords.Count,
                required,
                present,
                absent,
                late,
                leave,
                excused,
                CalculateAttendanceRate(present, late, required));
        }).ToList();

        var totalPresent = records.Count(x => x.Status == AttendanceStatus.Present);
        var totalAbsent = records.Count(x => x.Status == AttendanceStatus.Absent);
        var totalLate = records.Count(x => x.Status == AttendanceStatus.Late);
        var totalLeave = records.Count(x => x.Status == AttendanceStatus.Leave);
        var totalExcused = records.Count(x => x.Status == AttendanceStatus.Excused);
        var totalRequired = records.Count - totalExcused;
        var summary = new AttendanceStatisticsSummary(
            students.Count,
            sessions.Count,
            records.Count,
            totalRequired,
            CalculateAttendanceRate(totalPresent, totalLate, totalRequired),
            students.Count(x =>
                x.RequiredCount > 0 &&
                x.PresentCount == x.RequiredCount),
            students.Count(x => x.AbsentCount > 0 || x.LateCount > 0));
        var distribution = new[]
        {
            new AttendanceStatusStatistics(
                AttendanceStatus.Present,
                SharedResourceText.Get("Attendance.Status.Present"),
                totalPresent),
            new AttendanceStatusStatistics(
                AttendanceStatus.Absent,
                SharedResourceText.Get("Attendance.Status.Absent"),
                totalAbsent),
            new AttendanceStatusStatistics(
                AttendanceStatus.Late,
                SharedResourceText.Get("Attendance.Status.Late"),
                totalLate),
            new AttendanceStatusStatistics(
                AttendanceStatus.Leave,
                SharedResourceText.Get("Attendance.Status.Leave"),
                totalLeave),
            new AttendanceStatusStatistics(
                AttendanceStatus.Excused,
                SharedResourceText.Get("Attendance.Status.Excused"),
                totalExcused)
        };

        return new AttendanceCourseStatistics(
            course,
            summary,
            distribution,
            sessions,
            students);
    }

    private static decimal? CalculateAttendanceRate(
        int present,
        int late,
        int required)
    {
        if (required <= 0) return null;
        return Math.Round(
            (present + late) * 100m / required,
            1,
            MidpointRounding.AwayFromZero);
    }

    private static byte[] CreateStatisticsWorkbook(
        AttendanceCourseStatistics statistics)
    {
        using var workbook = new XLWorkbook();
        var overview = workbook.Worksheets.Add(SharedResourceText.Get("Exports.AttendanceStatistics.OverviewSheet"));
        overview.Cell("A1").Value = SharedResourceText.Get("Exports.FileNames.CourseAttendanceStatistics");
        overview.Cell("A1").Style.Font.Bold = true;
        overview.Cell("A1").Style.Font.FontSize = 16;
        overview.Cell("A1").Style.Font.FontColor = XLColor.FromHtml("#1F3A6D");
        var overviewRows = new (string Label, object? Value)[]
        {
            (SharedResourceText.Get("Exports.Columns.Course"), $"{statistics.Course.CourseCode} {statistics.Course.CourseName}"),
            (SharedResourceText.Get("Exports.AttendanceStatistics.TeachingTask"), statistics.Course.TaskNumber),
            (SharedResourceText.Get("Exports.Columns.Term"), statistics.Course.TermName),
            (SharedResourceText.Get("Exports.AttendanceStatistics.StudentCount"), statistics.Summary.StudentCount),
            (SharedResourceText.Get("Exports.AttendanceStatistics.SubmittedSessions"), statistics.Summary.SubmittedSheetCount),
            (SharedResourceText.Get("Exports.AttendanceStatistics.RecordCount"), statistics.Summary.RecordCount),
            (SharedResourceText.Get("Exports.AttendanceStatistics.OverallRate"), statistics.Summary.OverallAttendanceRate),
            (SharedResourceText.Get("Exports.AttendanceStatistics.PerfectCount"), statistics.Summary.PerfectAttendanceCount),
            (SharedResourceText.Get("Exports.AttendanceStatistics.AbnormalCount"), statistics.Summary.AbnormalStudentCount),
            (SharedResourceText.Get("Exports.AttendanceStatistics.Method"), SharedResourceText.Get("Exports.AttendanceStatistics.MethodText"))
        };
        for (var index = 0; index < overviewRows.Length; index++)
        {
            var row = index + 3;
            overview.Cell(row, 1).Value = overviewRows[index].Label;
            overview.Cell(row, 1).Style.Font.Bold = true;
            if (overviewRows[index].Value is decimal rate)
            {
                overview.Cell(row, 2).Value = rate / 100m;
                overview.Cell(row, 2).Style.NumberFormat.Format = "0.0%";
            }
            else
            {
                overview.Cell(row, 2).Value =
                    overviewRows[index].Value?.ToString() ?? SharedResourceText.Get("Exports.AttendanceStatistics.Unavailable");
            }
        }
        overview.Column(1).Width = 22;
        overview.Column(2).Width = 58;
        overview.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var studentSheet = workbook.Worksheets.Add(SharedResourceText.Get("Exports.AttendanceStatistics.StudentSheet"));
        var studentHeaders = new[]
        {
            SharedResourceText.Get("Exports.Columns.StudentNumber"), SharedResourceText.Get("Exports.Columns.Name"), SharedResourceText.Get("Exports.Columns.AdministrativeClass"), SharedResourceText.Get("Exports.AttendanceStatistics.CountedSessions"), SharedResourceText.Get("Exports.AttendanceStatistics.ExpectedSessions"),
            SharedResourceText.Get("Attendance.Status.Present"), SharedResourceText.Get("Attendance.Status.Absent"), SharedResourceText.Get("Attendance.Status.Late"), SharedResourceText.Get("Attendance.Status.Leave"), SharedResourceText.Get("Attendance.Status.Excused"), SharedResourceText.Get("Exports.AttendanceStatistics.AttendanceRate")
        };
        WriteHeader(studentSheet, studentHeaders);
        for (var index = 0; index < statistics.Students.Count; index++)
        {
            var student = statistics.Students[index];
            var row = index + 2;
            studentSheet.Cell(row, 1).Value = student.StudentNumber;
            studentSheet.Cell(row, 2).Value = student.StudentName;
            studentSheet.Cell(row, 3).Value = student.ClassName;
            studentSheet.Cell(row, 4).Value = student.TotalCount;
            studentSheet.Cell(row, 5).Value = student.RequiredCount;
            studentSheet.Cell(row, 6).Value = student.PresentCount;
            studentSheet.Cell(row, 7).Value = student.AbsentCount;
            studentSheet.Cell(row, 8).Value = student.LateCount;
            studentSheet.Cell(row, 9).Value = student.LeaveCount;
            studentSheet.Cell(row, 10).Value = student.ExcusedCount;
            if (student.AttendanceRate.HasValue)
            {
                studentSheet.Cell(row, 11).Value =
                    student.AttendanceRate.Value / 100m;
                studentSheet.Cell(row, 11).Style.NumberFormat.Format = "0.0%";
            }
            else
            {
                studentSheet.Cell(row, 11).Value = SharedResourceText.Get("Exports.AttendanceStatistics.Unavailable");
            }
        }
        FinishDataSheet(studentSheet, studentHeaders.Length);

        var sessionSheet = workbook.Worksheets.Add(SharedResourceText.Get("Exports.AttendanceStatistics.SessionSheet"));
        var sessionHeaders = new[]
        {
            SharedResourceText.Get("Exports.Columns.Date"), SharedResourceText.Get("Exports.AttendanceStatistics.SessionName"), SharedResourceText.Get("Exports.AttendanceStatistics.SessionRecords"), SharedResourceText.Get("Exports.AttendanceStatistics.ExpectedStudents"),
            SharedResourceText.Get("Attendance.Status.Present"), SharedResourceText.Get("Attendance.Status.Absent"), SharedResourceText.Get("Attendance.Status.Late"), SharedResourceText.Get("Attendance.Status.Leave"), SharedResourceText.Get("Attendance.Status.Excused"), SharedResourceText.Get("Exports.AttendanceStatistics.AttendanceRate")
        };
        WriteHeader(sessionSheet, sessionHeaders);
        for (var index = 0; index < statistics.Sessions.Count; index++)
        {
            var session = statistics.Sessions[index];
            var row = index + 2;
            sessionSheet.Cell(row, 1).Value = session.AttendanceDate;
            sessionSheet.Cell(row, 1).Style.DateFormat.Format = "yyyy-mm-dd";
            sessionSheet.Cell(row, 2).Value = session.Name;
            sessionSheet.Cell(row, 3).Value = session.TotalCount;
            sessionSheet.Cell(row, 4).Value = session.RequiredCount;
            sessionSheet.Cell(row, 5).Value = session.PresentCount;
            sessionSheet.Cell(row, 6).Value = session.AbsentCount;
            sessionSheet.Cell(row, 7).Value = session.LateCount;
            sessionSheet.Cell(row, 8).Value = session.LeaveCount;
            sessionSheet.Cell(row, 9).Value = session.ExcusedCount;
            if (session.AttendanceRate.HasValue)
            {
                sessionSheet.Cell(row, 10).Value =
                    session.AttendanceRate.Value / 100m;
                sessionSheet.Cell(row, 10).Style.NumberFormat.Format = "0.0%";
            }
            else
            {
                sessionSheet.Cell(row, 10).Value = SharedResourceText.Get("Exports.AttendanceStatistics.Unavailable");
            }
        }
        FinishDataSheet(sessionSheet, sessionHeaders.Length);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteHeader(
        IXLWorksheet sheet,
        IReadOnlyList<string> headers)
    {
        for (var index = 0; index < headers.Count; index++)
        {
            var cell = sheet.Cell(1, index + 1);
            cell.Value = headers[index];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F3A6D");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }

    private static void FinishDataSheet(IXLWorksheet sheet, int columnCount)
    {
        sheet.SheetView.FreezeRows(1);
        sheet.RangeUsed()?.SetAutoFilter();
        sheet.Columns(1, columnCount).AdjustToContents(10, 28);
        sheet.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Attendance.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

}

public sealed record AttendanceSheetRequest(
    Guid TeachingTaskId,
    [MaxLength(120)] string Name,
    DateTime AttendanceDate,
    [MaxLength(500)] string? Notes,
    AttendanceCheckInMethod? CheckInMethod,
    [Range(1, 180)] int? CheckInDurationMinutes,
    [Range(-90, 90)] decimal? TargetLatitude,
    [Range(-180, 180)] decimal? TargetLongitude,
    [Range(20, 1000)] int? LocationRadiusMeters,
    [Range(1, 24)] int PeriodCount = 1);

public sealed record AttendancePeriodCountRequest([Range(1, 24)] int PeriodCount);
public sealed record ExamEligibilityReviewRequest(bool Cancelled, [MaxLength(500)] string? Comment);

public sealed record AttendanceRecordsRequest(
    IReadOnlyCollection<AttendanceRecordRequest> Records);

public sealed record AttendanceRecordRequest(
    Guid StudentId,
    AttendanceStatus Status,
    [MaxLength(300)] string? Notes);

public sealed record AttendanceAppealRequest(
    Guid AttendanceSheetId,
    [Required, MaxLength(500)] string Reason);

public sealed record AttendanceAppealReviewRequest(
    bool Approve,
    [MaxLength(300)] string? Comment);

public sealed record AttendanceCheckInRequest(
    Guid? AttendanceSheetId,
    [MaxLength(64)] string? Token,
    [Range(-90, 90)] decimal? Latitude,
    [Range(-180, 180)] decimal? Longitude,
    [Range(0, 5000)] double? AccuracyMeters,
    [MaxLength(128)] string? DeviceId = null,
    [MaxLength(32)] string? DevicePlatform = null);

public sealed record AttendanceCourseStatistics(
    AttendanceStatisticsCourse Course,
    AttendanceStatisticsSummary Summary,
    IReadOnlyList<AttendanceStatusStatistics> StatusDistribution,
    IReadOnlyList<AttendanceSessionStatistics> Sessions,
    IReadOnlyList<AttendanceStudentStatistics> Students);

public sealed record AttendanceStatisticsCourse(
    Guid Id,
    string TaskNumber,
    string TaskName,
    string CourseCode,
    string CourseName,
    string TermName);

public sealed record AttendanceStatisticsSummary(
    int StudentCount,
    int SubmittedSheetCount,
    int RecordCount,
    int RequiredCount,
    decimal? OverallAttendanceRate,
    int PerfectAttendanceCount,
    int AbnormalStudentCount);

public sealed record AttendanceStatusStatistics(
    AttendanceStatus Status,
    string Label,
    int Count);

public sealed record AttendanceSessionStatistics(
    Guid Id,
    string Name,
    DateTime AttendanceDate,
    int TotalCount,
    int RequiredCount,
    int PresentCount,
    int AbsentCount,
    int LateCount,
    int LeaveCount,
    int ExcusedCount,
    decimal? AttendanceRate);

public sealed record AttendanceStudentStatistics(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string ClassName,
    int TotalCount,
    int RequiredCount,
    int PresentCount,
    int AbsentCount,
    int LateCount,
    int LeaveCount,
    int ExcusedCount,
    decimal? AttendanceRate);

internal sealed record AttendanceStatisticsStudentIdentity(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string ClassName);

internal sealed record AttendanceStatisticsSheet(
    Guid Id,
    string Name,
    DateTime AttendanceDate);

internal sealed record AttendanceStatisticsRecord(
    Guid AttendanceSheetId,
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string ClassName,
    AttendanceStatus Status);

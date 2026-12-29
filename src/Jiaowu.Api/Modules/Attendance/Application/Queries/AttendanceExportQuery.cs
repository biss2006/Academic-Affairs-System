using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class AttendanceExportQuery(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<(byte[] Bytes, string Name)?> Export(Guid id, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var tasks = AcademicDataScopeQueries.ForGradesAndAttendance(db, scope);
        var sheetData = await db.AttendanceSheets.AsNoTracking()
            .Where(x => x.Id == id && tasks.Any(task => task.Id == x.TeachingTaskId))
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
        if (sheetData is null) return null;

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
        return (bytes,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AttendanceSheet"), ".xlsx", sheetData.TaskNumber, sheetData.AttendanceDate.ToString("yyyyMMdd")));
    }
}

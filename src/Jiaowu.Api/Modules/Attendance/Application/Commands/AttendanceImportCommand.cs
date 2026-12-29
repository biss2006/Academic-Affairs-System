using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Excel;
using static Jiaowu.Api.Modules.Attendance.Application.Commands.SheetCommandResult;

namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal sealed class AttendanceImportCommand(AppDbContext db, AttendanceTaskAccess access)
{
    internal async Task<SheetCommandResult> Import(Guid id,
        Func<CancellationToken, Task<IReadOnlyList<ExcelRow>>> readRows, CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new Missing();
        if (!access.CanManageSheet(sheet)) return new Denied();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return new Conflict("Attendance.Sheet.SubmittedCannotImport");

        var rows = await readRows(cancellationToken);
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
        return new Imported(updated);
    }
}

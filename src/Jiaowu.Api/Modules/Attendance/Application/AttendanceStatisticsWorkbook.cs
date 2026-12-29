using ClosedXML.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Attendance.Contracts;

namespace Jiaowu.Api.Modules.Attendance.Application;

internal static class AttendanceStatisticsWorkbook
{
    internal static byte[] CreateStatisticsWorkbook(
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
}

using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.CourseSelection.Contracts;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal static class EnrollmentExport
{
    public static string[] EnrollmentExportHeaders => TabularExport.LocalizeHeaders(
        "Term", "OfferingDepartment", "CourseCode", "CourseName", "TeachingClass", "StudentNumber", "Name", "Major",
        "AdministrativeClass", "Cohort", "EnrollmentStatus", "EnrollmentType", "EnrolledAt", "WithdrawnAt",
        "ExemptionApproval");
    public static string[] StudentEnrollmentExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Major", "AdministrativeClass", "Cohort", "EnrolledCourses", "InProgressCredits");

    public static async Task<List<IReadOnlyList<object?>>> RowsAsync(
        IAsyncEnumerable<CourseEnrollmentListItem> items, CancellationToken cancellationToken)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var x in items.WithCancellation(cancellationToken))
        {
            rows.Add([
                x.TermName, x.CollegeName, x.CourseCode, x.CourseName, x.TaskNumber,
                x.StudentNumber, x.StudentName, x.MajorName, x.ClassName, x.Grade,
                Status(x.Status), SharedResourceText.Get($"CourseSelection.Export.Type.{x.EnrollmentType}"),
                x.EnrolledAt, x.WithdrawnAt, x.ExemptionStatus switch
                {
                    ApprovalStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingReview"),
                    ApprovalStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"),
                    ApprovalStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"),
                    _ => "—"
                }
            ]);
        }
        return rows;
    }

    public static async Task<List<IReadOnlyList<object?>>> SummariesAsync(
        IAsyncEnumerable<CourseEnrollmentListItem> items, CancellationToken cancellationToken)
    {
        var rows = new List<IReadOnlyList<object?>>();
        var courses = new List<string>();
        decimal credits = 0;
        CourseEnrollmentListItem? previous = null;

        void AddSummary(CourseEnrollmentListItem student)
        {
            rows.Add([student.StudentNumber, student.StudentName, student.MajorName,
                student.ClassName, student.Grade,
                string.Join(SharedResourceText.Get("CourseSelection.Export.Separator"), courses), credits]);
        }

        // Rows are ordered by student so only one student's course descriptions need buffering.
        await foreach (var item in items.WithCancellation(cancellationToken))
        {
            if (previous is not null && previous.StudentId != item.StudentId)
            {
                AddSummary(previous);
                courses.Clear();
                credits = 0;
            }
            previous = item;
            courses.Add(SharedResourceText.Get("CourseSelection.Export.Course",
                item.TermName, item.CourseCode, item.CourseName, Status(item.Status)));
            if (item.Status == CourseEnrollmentStatus.Enrolled) credits += item.Credits;
        }
        if (previous is not null) AddSummary(previous);
        return rows;
    }

    private static string Status(CourseEnrollmentStatus status) =>
        SharedResourceText.Get($"CourseSelection.Export.Status.{status}");
}

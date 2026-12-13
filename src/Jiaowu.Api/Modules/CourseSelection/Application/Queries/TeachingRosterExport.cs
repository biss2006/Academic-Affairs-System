using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.CourseSelection.Contracts;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal static class TeachingRosterExport
{
    public static string[] Headers => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Class", "Major", "Phone", "Email", "WeChat", "EmergencyContact",
        "EmergencyRelationship", "EmergencyPhone", "SpecialFlag", "SpecialNotes", "EntryMethod", "SelectedAt", "Term",
        "CourseCode", "CourseName", "TeachingClassCode", "TeachingClassName", "College", "EnrollmentYear", "Gender");

    public static List<IReadOnlyList<object?>> Rows(
        TeacherTeachingTaskInfo task, IReadOnlyList<TeachingTaskRosterStudent> students) =>
        students.Select(student => new List<object?>
            {
                student.StudentNumber,
                student.Name,
                student.ClassName,
                student.MajorName,
                student.Phone,
                student.Email,
                student.WeChat,
                student.EmergencyContactName,
                student.EmergencyContactRelationship,
                student.EmergencyContactPhone,
                student.SpecialTags,
                student.SpecialNeeds,
                SharedResourceText.Get(student.EnrolledAt.HasValue
                    ? "CourseSelection.Export.Selected" : "CourseSelection.Export.AssignedClass"),
                student.EnrolledAt?.ToString("yyyy-MM-dd HH:mm") ?? "-",
                task.TermName, task.CourseCode, task.CourseName, task.TaskNumber, task.TaskName,
                student.CollegeName, student.EnrollmentYear, student.Gender switch
                {
                    Gender.Male => SharedResourceText.Get("Exports.Values.Male"),
                    Gender.Female => SharedResourceText.Get("Exports.Values.Female"),
                    _ => SharedResourceText.Get("Exports.Values.Unknown")
                }
            }).ToList<IReadOnlyList<object?>>();
}

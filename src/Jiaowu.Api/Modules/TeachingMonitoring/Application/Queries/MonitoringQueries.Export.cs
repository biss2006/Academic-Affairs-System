using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Application.Queries;

internal sealed partial class MonitoringQueries
{
    internal async Task<List<IReadOnlyList<object?>>> ExportRows(
        Guid? academicTermId, Guid? collegeId, string? keyword, bool attentionOnly, CancellationToken cancellationToken)
    {
        var rows = await Ordered(FilterTasks(academicTermId, collegeId, keyword, attentionOnly))
            .Select(x => new
            {
                TermName = x.AcademicTerm!.Name, CollegeName = x.Course!.College!.Name,
                x.Course.Code, CourseName = x.Course.Name, x.TaskNumber,
                TeacherNames = x.Teachers.OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name).ToArray(),
                GradeStatus = db.GradeSheets.Where(s => s.TeachingTaskId == x.Id).Select(s => (GradeSheetStatus?)s.Status).FirstOrDefault(),
                ExperimentCount = db.ExperimentProjects.Count(p => p.TeachingTaskId == x.Id &&
                    (p.Status == ExperimentProjectStatus.Published || p.Status == ExperimentProjectStatus.Closed)),
                PublishedExperimentCount = db.ExperimentProjects.Count(p => p.TeachingTaskId == x.Id &&
                    p.GradeSheet != null && p.GradeSheet.Status == ExperimentGradeSheetStatus.Published)
            }).Take(5000).ToListAsync(cancellationToken);
        return rows.Select(x => (IReadOnlyList<object?>)
            [x.TermName, x.CollegeName, x.Code, x.CourseName, x.TaskNumber, string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), x.TeacherNames),
             GradeLabel(x.GradeStatus), x.ExperimentCount, x.PublishedExperimentCount]).ToList();
    }

    private static string GradeLabel(GradeSheetStatus? status) => SharedResourceText.Get(status switch
    {
        GradeSheetStatus.Draft => "Exports.Values.LabGradeStatus.Draft",
        GradeSheetStatus.Submitted => "Exports.Values.LabGradeStatus.Submitted",
        GradeSheetStatus.Approved => "Exports.Values.LabGradeStatus.Approved",
        GradeSheetStatus.Published => "Exports.Values.LabGradeStatus.Published",
        GradeSheetStatus.Returned => "Exports.Values.LabGradeStatus.Returned",
        _ => "Exports.Notes.NoGradeSheet"
    });
}

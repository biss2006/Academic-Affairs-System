using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Queries;

internal sealed class CourseImpactQuery(AppDbContext db)
{
    internal async Task<List<CourseImpactItem>> GetCourseImpactAsync(StudentStatusChange change, CancellationToken token)
    {
        var term = await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.Id == change.AffectedTermId, token);
        var studentId = change.StudentId;
        var classId = change.Student!.AdministrativeClassId;
        var isClassMove = change.Type is StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer;
        var targetClassId = change.TargetClassId;
        var tasks = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.AcademicTerm!.StartDate >= term.StartDate &&
                (isClassMove
                ? x.Classes.Any(c => c.AdministrativeClassId == classId) &&
                  !x.Classes.Any(c => c.AdministrativeClassId == targetClassId)
                : x.Classes.Any(c => c.AdministrativeClassId == classId) ||
                 db.CourseEnrollments.Any(e => e.StudentId == studentId &&
                    e.CourseSelectionOffering!.TeachingTaskId == x.Id &&
                    (e.Status == CourseEnrollmentStatus.Enrolled || e.Status == CourseEnrollmentStatus.Waitlisted))))
            .Select(x => new { x.Id, x.Name, TermName = x.AcademicTerm!.Name })
            .ToListAsync(token);
        var ids = tasks.Select(x => x.Id).ToArray();
        var grades = await db.GradeRecords.AsNoTracking()
            .Where(x => x.StudentId == studentId && ids.Contains(x.GradeSheet!.TeachingTaskId))
            .Select(x => new
            {
                x.Id,
                x.GradeSheet!.TeachingTaskId,
                x.PublishedAt,
                SheetStatus = x.GradeSheet.Status,
                x.GradeSheet.RegularWeight,
                x.GradeSheet.FinalWeight,
                x.GradeSheet.EvaluationMethod,
                x.ExamStatus,
                x.RegularScore,
                x.FinalScore,
                x.TotalScore,
                x.GradePoint,
                x.IsPassed,
                x.Result,
                x.Notes,
                HasScores = x.ItemScores.Any(s => s.Score != null),
                HasSubmissions = x.ScoreSubmissions.Any() || x.SubmissionBatches.Any(),
                HasReferences = db.GradeModifications.Any(m => m.GradeRecordId == x.Id) ||
                    db.GradeAppeals.Any(a => a.GradeRecordId == x.Id) ||
                    db.MakeupExamEnrollments.Any(e => e.SourceGradeRecordId == x.Id)
            })
            .ToListAsync(token);
        var gradeIds = grades.Select(x => x.Id).ToArray();
        var itemScores = await db.GradeItemScores.AsNoTracking().Where(x => gradeIds.Contains(x.GradeRecordId))
            .Select(x => new { x.GradeRecordId, x.GradeItemId, Name = x.GradeItem!.Name, x.GradeItem.Weight, x.Score }).ToListAsync(token);
        var localToday = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var futureBookingCounts = await db.ExperimentBookings.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.Status == ExperimentBookingStatus.Booked &&
                x.ExperimentSession!.Status == ExperimentSessionStatus.Scheduled && x.ExperimentSession.SessionDate > localToday &&
                ids.Contains(x.ExperimentProject!.TeachingTaskId))
            .GroupBy(x => x.ExperimentProject!.TeachingTaskId)
            .Select(group => new { TaskId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.TaskId, x => x.Count, token);
        return tasks.Select(task =>
        {
            var records = grades.Where(x => x.TeachingTaskId == task.Id).ToArray();
            var disposition = records.Length == 0 ? "Remove" : records.All(x =>
                (x.PublishedAt != null || x.SheetStatus == GradeSheetStatus.Published) &&
                x.ExamStatus is GradeExamStatus.Normal or GradeExamStatus.Makeup or GradeExamStatus.Exempt &&
                (x.TotalScore != null || x.IsPassed != null || x.Result != null)) ? "KeepGrade" :
                records.All(x => x.PublishedAt == null &&
                    x.SheetStatus is GradeSheetStatus.Draft or GradeSheetStatus.Returned &&
                    x.ExamStatus == GradeExamStatus.Normal && x.RegularScore == null && x.FinalScore == null &&
                    x.TotalScore == null && x.GradePoint == null && x.IsPassed == null && x.Result == null &&
                    x.Notes == null && !x.HasScores && !x.HasSubmissions && !x.HasReferences)
                    ? "RemoveEmptyGrade" : records.All(x => x.PublishedAt == null &&
                        x.SheetStatus is GradeSheetStatus.Draft or GradeSheetStatus.Returned &&
                        !x.HasSubmissions && !x.HasReferences) ? "ArchiveDraftGrade" : "ReviewRequired";
            var grade = records.FirstOrDefault();
            var preview = grade is null ? null : new CourseImpactGrade(grade.RegularScore, grade.FinalScore,
                grade.TotalScore, grade.GradePoint, grade.Result?.ToString(), grade.IsPassed, grade.ExamStatus.ToString(), grade.Notes,
                grade.RegularWeight, grade.FinalWeight, grade.EvaluationMethod.ToString(),
                itemScores.Where(x => x.GradeRecordId == grade.Id)
                    .Select(x => new CourseImpactItemScore(x.GradeItemId, x.Name, x.Weight, x.Score)).ToArray());
            return new CourseImpactItem(task.Id, task.Name, task.TermName, disposition, preview, futureBookingCounts.GetValueOrDefault(task.Id));
        }).ToList();
    }
}

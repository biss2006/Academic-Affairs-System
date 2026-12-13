using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed record StudentTranscript(TranscriptStudent Student, IReadOnlyList<TranscriptCourse> Records);
internal sealed record TranscriptStudent(Guid Id, string StudentNumber, string Name, string ClassName, string MajorName);
internal sealed record TranscriptComponent(string Name, decimal Weight, decimal? Score);
internal sealed record TranscriptCourse(
    Guid Id, Guid GradeSheetId, Guid AcademicTermId, string TermName, Guid TeachingTaskId, string TaskNumber,
    string CourseCode, string CourseName, decimal Credits, decimal? RegularScore, decimal RegularWeight,
    IEnumerable<TranscriptComponent> ItemScores, decimal? FinalScore, decimal FinalWeight, decimal? TotalScore,
    decimal? GradePoint, GradeEvaluationMethod EvaluationMethod, GradeResult? Result, bool? IsPassed,
    GradeExamStatus ExamStatus, DateTime? PublishedAt);

internal sealed class StudentTranscriptQuery(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<StudentTranscript?> ExecuteAsync(Guid? academicTermId, CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new TranscriptStudent(x.Id, x.StudentNumber, x.Name,
                x.AdministrativeClass!.Name, x.AdministrativeClass.Major!.Name))
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null) return null;

        var source = db.GradeRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == student.Id &&
                (x.PublishedAt != null ||
                 x.GradeSheet!.Status == GradeSheetStatus.Published));
        if (academicTermId.HasValue)
            source = source.Where(x =>
                x.GradeSheet!.TeachingTask!.AcademicTermId == academicTermId);
        var records = await source
            .OrderByDescending(x => x.GradeSheet!.TeachingTask!.AcademicTerm!.StartDate)
            .ThenBy(x => x.GradeSheet!.TeachingTask!.Course!.Code)
            .ThenBy(x => x.Id)
            .Select(x => new TranscriptCourse(
                x.Id, x.GradeSheetId, x.GradeSheet!.TeachingTask!.AcademicTermId,
                x.GradeSheet.TeachingTask.AcademicTerm!.Name, x.GradeSheet.TeachingTaskId,
                x.GradeSheet.TeachingTask.TaskNumber, x.GradeSheet.TeachingTask.Course!.Code,
                x.GradeSheet.TeachingTask.Course.Name, x.GradeSheet.TeachingTask.Course.Credits,
                x.RegularScore, x.GradeSheet.RegularWeight,
                x.ItemScores.OrderBy(score => score.GradeItem!.SortOrder).ThenBy(score => score.GradeItemId)
                    .Select(score => new TranscriptComponent(score.GradeItem!.Name, score.GradeItem.Weight, score.Score)),
                x.FinalScore, x.GradeSheet.FinalWeight, x.TotalScore, x.GradePoint,
                x.GradeSheet.EvaluationMethod, x.Result, x.IsPassed, x.ExamStatus,
                x.PublishedAt ?? x.GradeSheet.PublishedAt))
            .ToListAsync(cancellationToken);
        return new StudentTranscript(student, records);
    }
}

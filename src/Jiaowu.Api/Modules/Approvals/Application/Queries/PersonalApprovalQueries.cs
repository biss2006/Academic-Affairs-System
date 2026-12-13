using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed class PersonalApprovalQueries(AppDbContext db, ApprovalQueryScope scope)
{
    private async Task<List<T>?> ForStudentAsync<T>(Func<Guid, IQueryable<T>> query, CancellationToken ct)
    {
        var id = await db.Students.AsNoTracking().Where(x => x.UserId == scope.Current.UserId)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        return id.HasValue ? await query(id.Value).ToListAsync(ct) : null;
    }

    public Task<List<StudentCourseApplicationRecord>?> ExemptionsAsync(CancellationToken ct) =>
        ForStudentAsync(studentId => db.CourseExemptions.AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new StudentCourseApplicationRecord(
                x.Id, x.Status, x.Reason, x.ReviewComment, x.SubmittedAt, x.TeachingTask!.Course!.Name)), ct);

    public Task<List<StudentCourseApplicationRecord>?> DeferredAsync(CancellationToken ct) =>
        ForStudentAsync(studentId => db.DeferredExams.AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new StudentCourseApplicationRecord(
                x.Id, x.Status, x.Reason, x.ReviewComment, x.SubmittedAt, x.TeachingTask!.Course!.Name)), ct);

    public Task<List<StudentCourseSubstitutionRecord>?> SubstitutionsAsync(CancellationToken ct) =>
        ForStudentAsync(studentId => db.CourseSubstitutions.AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new StudentCourseSubstitutionRecord(
                x.Id,
                x.Status,
                x.Reason,
                x.ReviewComment,
                x.SubmittedAt,
                x.OriginalCourse!.Code,
                x.OriginalCourse.Name,
                x.SubstituteCourse!.Code,
                x.SubstituteCourse.Name)), ct);

    public Task<List<StudentApprovalCourseOption>?> CoursesAsync(CancellationToken ct) =>
        ForStudentAsync(studentId => new CourseApplicationQueries(db).AvailableTasks(studentId)
            .OrderByDescending(x => x.AcademicTerm!.IsCurrent)
            .ThenByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber).ThenBy(x => x.Id)
            .Select(x => new StudentApprovalCourseOption(
                x.Id,
                x.CourseId,
                x.TaskNumber,
                x.Course!.Code,
                x.Course.Name,
                x.Course.Credits,
                x.AcademicTerm!.Name,
                x.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .ThenBy(item => item.Teacher!.Name)
                    .Select(item => item.Teacher!.Name),
                db.ScheduleEntries.Any(entry =>
                    entry.TeachingTaskId == x.Id &&
                    entry.SchedulePlan!.Status == SchedulePlanStatus.Published),
                x.SchedulingMode)), ct);

    public Task<List<StudentApprovalGradeOption>?> GradesAsync(CancellationToken ct) =>
        ForStudentAsync(studentId => db.GradeRecords.AsNoTracking()
            .Where(x => x.StudentId == studentId &&
                        (x.PublishedAt != null ||
                         x.GradeSheet!.Status == GradeSheetStatus.Published))
            .OrderByDescending(x => x.PublishedAt ?? x.GradeSheet!.PublishedAt).ThenBy(x => x.Id)
            .Select(x => new StudentApprovalGradeOption(
                x.GradeSheet!.TeachingTask!.CourseId,
                x.GradeSheet.TeachingTask.Course!.Code,
                x.GradeSheet.TeachingTask.Course.Name,
                x.GradeSheet.TeachingTask.Course.Credits,
                x.TotalScore,
                x.GradePoint,
                x.ExamStatus,
                x.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeSheet.TeachingTask.TaskNumber,
                x.PublishedAt ?? x.GradeSheet.PublishedAt)), ct);

    public Task<List<GradeChangeOption>> GradeRecordsAsync(CancellationToken ct) =>
        scope.AssignedGradeRecords.AsNoTracking()
            .Where(x => x.PublishedAt != null || x.GradeSheet!.Status == GradeSheetStatus.Published)
            .OrderBy(x => x.GradeSheet!.TeachingTask!.Course!.Code)
            .ThenBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Select(x => new GradeChangeOption(
                x.Id, x.Student!.Name, x.Student.StudentNumber, x.GradeSheet!.TeachingTask!.Course!.Name, x.TotalScore))
            .ToListAsync(ct);
}

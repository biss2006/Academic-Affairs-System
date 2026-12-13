using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed record CourseApplicant(Guid Id, string Name, Guid CollegeId, Guid MajorId, int Grade);

internal sealed class CourseApplicationQueries(AppDbContext db)
{
    public Task<CourseApplicant?> ApplicantAsync(Guid userId, CancellationToken ct) =>
        db.Students.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => new CourseApplicant(x.Id, x.Name, x.AdministrativeClass!.Major!.CollegeId,
                x.AdministrativeClass.MajorId, x.AdministrativeClass.Grade))
            .FirstOrDefaultAsync(ct);

    public IQueryable<TeachingTask> AvailableTasks(Guid studentId) =>
        db.TeachingTasks.AsNoTracking().Where(task =>
            task.Status == TeachingTaskStatus.Published &&
            !task.AcademicTerm!.IsArchived &&
            (task.AcademicTerm.IsCurrent ||
             db.ScheduleEntries.Any(entry =>
                 entry.TeachingTaskId == task.Id &&
                 entry.SchedulePlan!.Status == SchedulePlanStatus.Published)) &&
            (task.Classes.Any(item =>
                 item.AdministrativeClass!.Students.Any(student =>
                     student.Id == studentId)) ||
             db.CourseEnrollments.Any(enrollment =>
                 enrollment.StudentId == studentId &&
                 enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                 enrollment.CourseSelectionOffering!.TeachingTaskId ==
                     task.Id)));
}

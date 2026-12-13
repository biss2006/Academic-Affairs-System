using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.CourseSelection.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal sealed record TeacherTeachingTaskInfo(
    Guid Id,
    string TaskNumber,
    string TaskName,
    string CourseCode,
    string CourseName,
    int Capacity,
    string TermName);

internal sealed class TeachingRosterQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private IQueryable<TeachingTask> AccessibleTasks()
    {
        var userId = currentUserDataScope.Current.UserId;
        var isSuperAdmin = currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin);
        return db.TeachingTasks.AsNoTracking()
            .Where(x =>
                (x.Status == TeachingTaskStatus.Published ||
                 x.Status == TeachingTaskStatus.Closed) &&
                (isSuperAdmin || x.Teachers.Any(item => item.Teacher!.UserId == userId)));
    }

    public async Task<object> GetMyOfferings(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var offeringsQuery = db.CourseSelectionOfferings.AsNoTracking()
            .Where(x =>
                x.TeachingTask!.Teachers.Any(t =>
                    t.Teacher!.UserId == userId) &&
                x.CourseSelectionRound!.Status != CourseSelectionRoundStatus.Draft);
        if (academicTermId.HasValue)
            offeringsQuery = offeringsQuery.Where(x =>
                x.CourseSelectionRound!.AcademicTermId == academicTermId);
        return await offeringsQuery
            .OrderByDescending(x => x.CourseSelectionRound!.AcademicTerm!.StartDate)
            .ThenBy(x => x.TeachingTask!.Course!.Code)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                x.TeachingTask.AcademicTermId,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                RoundName = x.CourseSelectionRound!.Name,
                x.Capacity,
                EnrolledCount = x.Enrollments.Count(e =>
                    e.Status == CourseEnrollmentStatus.Enrolled),
                RoundStatus = x.CourseSelectionRound.Status
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<object> GetMyTeachingTasks(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = AccessibleTasks();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);

        var interruptedPairs = TeachingTaskRosterQuery.InterruptedPairs(db);
        return await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                TaskName = x.Name,
                x.MoodleCourseUrl,
                x.Status,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                x.Capacity,
                StudentCount = db.Students.Count(student =>
                    student.Status == StudentStatus.Active &&
                    !db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentId == student.Id && effect.TeachingTaskId == x.Id) &&
                    !interruptedPairs.Any(pair => pair.StudentId == student.Id && pair.TeachingTaskId == x.Id) &&
                    (x.Classes.Any(assignment =>
                         assignment.AdministrativeClassId ==
                         student.AdministrativeClassId) ||
                    db.CourseEnrollments.Any(enrollment =>
                        enrollment.StudentId == student.Id &&
                        enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                        enrollment.CourseSelectionOffering!.TeachingTaskId == x.Id)))
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<(TeacherTeachingTaskInfo Task, List<TeachingTaskRosterStudent> Students)?> LoadAsync(
        Guid id, CancellationToken cancellationToken)
    {
        var task = await GetAssignedTeachingTaskAsync(id, cancellationToken);
        if (task is null) return null;
        return (task, await LoadTeachingTaskRosterAsync(id, cancellationToken));
    }

    public Task<TeacherTeachingTaskInfo?> GetAssignedTeachingTaskAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        AccessibleTasks().Where(x => x.Id == id)
            .Select(x => new TeacherTeachingTaskInfo(
                x.Id,
                x.TaskNumber,
                x.Name,
                x.Course!.Code,
                x.Course.Name,
                x.Capacity,
                x.AcademicTerm!.Name))
            .FirstOrDefaultAsync(cancellationToken);

    private Task<List<TeachingTaskRosterStudent>> LoadTeachingTaskRosterAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken) =>
        TeachingTaskRosterQuery.ForTask(db, teachingTaskId)
            .AsNoTracking()
            .OrderBy(x => x.StudentNumber).ThenBy(x => x.Id)
            .Select(x => new TeachingTaskRosterStudent(
                x.Id,
                x.StudentNumber,
                x.Name,
                x.AdministrativeClass!.Name,
                x.AdministrativeClass.Major!.Name,
                x.Phone,
                x.Email,
                x.WeChat,
                x.EmergencyContactName,
                x.EmergencyContactRelationship,
                x.EmergencyContactPhone,
                x.SpecialTags,
                x.SpecialNeeds,
                db.CourseEnrollments
                    .Where(enrollment =>
                        enrollment.StudentId == x.Id &&
                        enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                        enrollment.CourseSelectionOffering!.TeachingTaskId ==
                        teachingTaskId)
                    .OrderByDescending(enrollment => enrollment.EnrolledAt)
                    .Select(enrollment => (DateTime?)enrollment.EnrolledAt)
                    .FirstOrDefault(),
                x.AdministrativeClass.Major!.College!.Name,
                x.EnrollmentYear,
                x.Gender))
            .ToListAsync(cancellationToken);
}

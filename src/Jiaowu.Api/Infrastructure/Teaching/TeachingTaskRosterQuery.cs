using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Teaching;

public static class TeachingTaskRosterQuery
{
    // Do not rely only on the list of tasks that happened to exist when leave
    // was approved. Tasks created later for an interrupted term are excluded as
    // well. A resumption closes an interval starting with the resumption term.
    public static IQueryable<InterruptedTaskStudent> InterruptedPairs(AppDbContext db) =>
        from task in db.TeachingTasks
        from leave in db.StudentStatusChanges
        where leave.State == StudentStatusChangeState.Approved &&
              (leave.Type == StudentStatusChangeType.Suspension || leave.Type == StudentStatusChangeType.Enlistment) &&
              leave.AffectedTermId != null && leave.ApprovedAt != null &&
              task.AcademicTerm!.StartDate >= leave.AffectedTerm!.StartDate &&
              !db.GradeRecords.Any(grade => grade.StudentId == leave.StudentId &&
                  grade.GradeSheet!.TeachingTaskId == task.Id &&
                  (grade.ExamStatus == GradeExamStatus.Normal || grade.ExamStatus == GradeExamStatus.Makeup || grade.ExamStatus == GradeExamStatus.Exempt) &&
                  (grade.TotalScore != null || grade.IsPassed != null || grade.Result != null) &&
                  grade.CreatedAt <= leave.ApprovedAt &&
                  (grade.PublishedAt != null && grade.PublishedAt <= leave.ApprovedAt ||
                   grade.PublishedAt == null && grade.GradeSheet.Status == GradeSheetStatus.Published &&
                   (grade.GradeSheet.PublishedAt == null || grade.GradeSheet.PublishedAt <= leave.ApprovedAt))) &&
              !db.StudentStatusChanges.Any(resumption => resumption.StudentId == leave.StudentId &&
                  resumption.State == StudentStatusChangeState.Approved &&
                  resumption.Type == StudentStatusChangeType.Resumption &&
                  resumption.AffectedTermId != null && resumption.ApprovedAt != null &&
                  resumption.ApprovedAt >= leave.ApprovedAt &&
                  task.AcademicTerm.StartDate >= resumption.AffectedTerm!.StartDate)
        select new InterruptedTaskStudent { TeachingTaskId = task.Id, StudentId = leave.StudentId };

    public static IQueryable<Guid> BlockedStudentIdsForTask(AppDbContext db, Guid teachingTaskId) =>
        db.StudentStatusChangeCourseEffects.Where(x => x.TeachingTaskId == teachingTaskId).Select(x => x.StudentId)
            .Concat(InterruptedPairs(db).Where(x => x.TeachingTaskId == teachingTaskId).Select(x => x.StudentId))
            .Distinct();

    public static IQueryable<Guid> BlockedTaskIdsForStudent(AppDbContext db, Guid studentId) =>
        db.StudentStatusChangeCourseEffects.Where(x => x.StudentId == studentId).Select(x => x.TeachingTaskId)
            .Concat(InterruptedPairs(db).Where(x => x.StudentId == studentId).Select(x => x.TeachingTaskId))
            .Distinct();

    public static IQueryable<Student> ForTask(AppDbContext db, Guid teachingTaskId)
    {
        var blockedStudents = BlockedStudentIdsForTask(db, teachingTaskId);
        return db.Students.Where(student =>
            student.Status == StudentStatus.Active &&
            !blockedStudents.Contains(student.Id) &&
            (db.TeachingTaskClasses.Any(assignment =>
                 assignment.TeachingTaskId == teachingTaskId &&
                 assignment.AdministrativeClassId == student.AdministrativeClassId) ||
            db.CourseEnrollments.Any(enrollment =>
                enrollment.StudentId == student.Id &&
                enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                enrollment.CourseSelectionOffering!.TeachingTaskId == teachingTaskId)));
    }

    public static IQueryable<Guid> TaskIdsForStudent(AppDbContext db, Guid studentId)
    {
        var classTaskIds = db.Students
            .Where(student =>
                student.Id == studentId &&
                student.Status == StudentStatus.Active)
            .SelectMany(student => db.TeachingTaskClasses
                .Where(assignment =>
                    assignment.AdministrativeClassId ==
                    student.AdministrativeClassId)
                .Select(assignment => assignment.TeachingTaskId));
        var enrolledTaskIds = db.CourseEnrollments
            .Where(enrollment =>
                enrollment.StudentId == studentId &&
                enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                enrollment.Student!.Status == StudentStatus.Active)
            .Select(enrollment =>
                enrollment.CourseSelectionOffering!.TeachingTaskId);
        var blockedTasks = BlockedTaskIdsForStudent(db, studentId);
        return classTaskIds.Concat(enrolledTaskIds).Distinct()
            .Where(taskId => !blockedTasks.Contains(taskId));
    }

    public static async Task<IReadOnlyList<TeachingTaskRosterEntry>> LoadForTasksAsync(
        AppDbContext db,
        IEnumerable<Guid> teachingTaskIds,
        CancellationToken cancellationToken)
    {
        var taskIds = teachingTaskIds.Distinct().ToArray();
        if (taskIds.Length == 0) return [];

        var assignments = await db.TeachingTaskClasses.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .Select(x => new
            {
                x.TeachingTaskId,
                x.AdministrativeClassId
            })
            .ToListAsync(cancellationToken);

        var classIds = assignments
            .Select(x => x.AdministrativeClassId)
            .Distinct()
            .ToArray();
        var classStudents = classIds.Length == 0
            ? []
            : await db.Students.AsNoTracking()
                .Where(x => x.Status == StudentStatus.Active)
                .WhereIn(classIds, x => x.AdministrativeClassId)
                .Select(x => new RosterStudent(
                    x.Id,
                    x.StudentNumber,
                    x.Name,
                    x.AdministrativeClassId,
                    x.AdministrativeClass!.Name))
                .ToListAsync(cancellationToken);

        var enrolledStudents = await db.CourseEnrollments.AsNoTracking()
            .Where(x => x.Status == CourseEnrollmentStatus.Enrolled &&
                        x.Student!.Status == StudentStatus.Active)
            .WhereIn(taskIds, x => x.CourseSelectionOffering!.TeachingTaskId)
            .Select(x => new TeachingTaskRosterEntry(
                x.CourseSelectionOffering!.TeachingTaskId,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                x.Student.AdministrativeClass!.Name))
            .ToListAsync(cancellationToken);

        var result = enrolledStudents.GroupBy(x => (x.TeachingTaskId, x.StudentId))
            .ToDictionary(group => group.Key, group => group.First());
        var studentsByClass = classStudents.ToLookup(x => x.AdministrativeClassId);
        foreach (var assignment in assignments)
        {
            foreach (var student in studentsByClass[assignment.AdministrativeClassId])
            {
                result.TryAdd(
                    (assignment.TeachingTaskId, student.StudentId),
                    new TeachingTaskRosterEntry(
                        assignment.TeachingTaskId,
                        student.StudentId,
                        student.StudentNumber,
                        student.Name,
                        student.ClassName));
            }
        }

        var resultStudentIds = result.Keys.Select(x => x.StudentId).Distinct().ToArray();
        var exclusions = await LoadBlockedPairsAsync(db, taskIds, resultStudentIds, cancellationToken);
        foreach (var exclusion in exclusions) result.Remove(exclusion);

        return result.Values
            .OrderBy(x => x.TeachingTaskId)
            .ThenBy(x => x.StudentNumber)
            .ToList();
    }

    public static async Task<HashSet<(Guid TeachingTaskId, Guid StudentId)>> LoadBlockedPairsAsync(
        AppDbContext db, IEnumerable<Guid> teachingTaskIds, IEnumerable<Guid> studentIds, CancellationToken token)
    {
        var tasks = teachingTaskIds.Distinct().ToArray();
        var students = studentIds.Distinct().ToArray();
        if (tasks.Length == 0 || students.Length == 0) return [];
        var effects = await db.StudentStatusChangeCourseEffects.AsNoTracking()
            .WhereIn(tasks, x => x.TeachingTaskId).WhereIn(students, x => x.StudentId)
            .Select(x => new { x.TeachingTaskId, x.StudentId }).ToListAsync(token);
        var pairs = effects.Select(x => (x.TeachingTaskId, x.StudentId)).ToHashSet();
        var interruptions = await InterruptedPairs(db).AsNoTracking()
            .WhereIn(tasks, x => x.TeachingTaskId).WhereIn(students, x => x.StudentId).ToListAsync(token);
        foreach (var entry in interruptions) pairs.Add((entry.TeachingTaskId, entry.StudentId));
        return pairs;
    }

    private sealed record RosterStudent(
        Guid StudentId,
        string StudentNumber,
        string Name,
        Guid AdministrativeClassId,
        string ClassName);
}

public sealed record TeachingTaskRosterEntry(
    Guid TeachingTaskId,
    Guid StudentId,
    string StudentNumber,
    string Name,
    string ClassName);

public sealed class InterruptedTaskStudent
{
    public Guid TeachingTaskId { get; init; }
    public Guid StudentId { get; init; }
}

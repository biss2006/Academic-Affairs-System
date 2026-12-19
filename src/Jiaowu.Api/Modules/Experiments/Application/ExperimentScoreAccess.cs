using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Experiments.Application;

internal sealed class ExperimentScoreAccess(AppDbContext db, CurrentUserScope current)
{
    public CurrentUserScope Current => current;
    public ExperimentGradeAccess Scope { get; } = new(db, current);

    public async Task<ExperimentGradeSheet?> LoadEditableSheetAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await Scope.ScopedSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .ThenInclude(x => x!.AdministrativeClass)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public bool CanInitialize(TeachingTask task) =>
        IsTaskOperable(task) &&
        (current.IsInRole(SystemRoles.SuperAdmin) ||
        current.IsInRole(SystemRoles.AcademicAdmin) ||
        current.IsInRole(SystemRoles.CollegeAdmin) ||
        IsAssignedTeacher(task));

    public bool CanEdit(TeachingTask task) =>
        IsTaskOperable(task) && (current.IsInRole(SystemRoles.SuperAdmin) ||
                                 IsAssignedTeacher(task));

    public bool CanEditBoundSessionRecords(
        ExperimentGradeSheet sheet,
        IReadOnlyCollection<ExperimentGradeRecordRequest> requestedRecords)
    {
        var scope = current;
        if (!IsTaskOperable(sheet.ExperimentProject!.TeachingTask!) ||
            sheet.ExperimentProject!.ArrangementMode != ExperimentArrangementMode.SelfScheduled ||
            scope.Scope != DataScope.Self || !scope.IsInRole(SystemRoles.Teacher) ||
            requestedRecords.Count == 0)
            return false;
        var requestedIds = requestedRecords.Select(x => x.Id).ToHashSet();
        return requestedIds.All(recordId => sheet.Records.Any(record =>
            record.Id == recordId &&
            record.ExperimentSession?.Instructors.Any(instructor =>
                instructor.Teacher?.UserId == scope.UserId) == true));
    }

    private bool IsAssignedTeacher(TeachingTask task) =>
        task.Teachers.Any(x =>
            x.Teacher?.UserId == current.UserId);

    private static bool IsTaskOperable(TeachingTask task) =>
        ExperimentGradeAccess.IsTaskOperable(task.Status);

    public bool IsPublisher() =>
        current.IsInRole(SystemRoles.SuperAdmin) ||
        current.IsInRole(SystemRoles.AcademicAdmin) ||
        current.IsInRole(SystemRoles.CollegeAdmin);

    public Task<Student?> CurrentStudentAsync(
        CancellationToken cancellationToken) =>
        db.Students.FirstOrDefaultAsync(x =>
            x.UserId == current.UserId &&
            x.Status == StudentStatus.Active,
            cancellationToken);
}

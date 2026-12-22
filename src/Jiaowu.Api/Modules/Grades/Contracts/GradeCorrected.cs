namespace Jiaowu.Api.Modules.Grades.Contracts;

internal sealed record GradeCorrected(Guid StudentId, Guid GradeSheetId, int EnrollmentYear, Guid ReviewerId);

internal interface IGradeCorrectedHandler
{
    Task HandleAsync(GradeCorrected change, CancellationToken cancellationToken);
    ValueTask AfterCommitAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

namespace Jiaowu.Api.Modules.Graduation.Contracts;

internal interface IGraduationRecalculation
{
    Task QueueDraftsAsync(int enrollmentYear, Guid requestedBy, CancellationToken token);
}

namespace Jiaowu.Api.Modules.Examinations.Application;

internal sealed record SignInFilter(
    DateOnly? StartDate = null, DateOnly? EndDate = null, Guid? BuildingId = null,
    Guid? ClassroomId = null, string? Keyword = null, string? Culture = null)
{
    public bool HasConditions => StartDate.HasValue || EndDate.HasValue ||
        BuildingId.HasValue || ClassroomId.HasValue || Keyword is not null;
}

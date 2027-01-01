using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Timetables;

namespace Jiaowu.Api.Modules.Timetables.Application.Queries;

internal enum TimetableFailure { InvalidType, Missing, Forbidden, InvalidSelection }

internal sealed class ManagedTimetableQuery(TimetableDataService timetableDataService, CurrentUserScope scope)
{
    public async Task<(TimetableData? Result, TimetableFailure? Error)> LoadAuthorizedAsync(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid academicTermId,
        Guid? schedulePlanId,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(resourceType))
            return (null, TimetableFailure.InvalidType);
        var result = await timetableDataService.BuildAsync(
            resourceType,
            resourceId,
            academicTermId,
            schedulePlanId,
            true,
            null,
            null,
            cancellationToken);
        if (result is null || schedulePlanId.HasValue && result.Plan is null)
            return (null, TimetableFailure.Missing);
        if (resourceType is TimetableResourceType.Class or TimetableResourceType.Teacher &&
            result.Subject.CollegeId.HasValue &&
            !scope.CanAccessCollege(result.Subject.CollegeId.Value))
            return (null, TimetableFailure.Forbidden);
        return (result, null);
    }

    public async Task<(List<TimetableData>? Items, TimetableFailure? Error)> BatchAsync(
        TimetableResourceType resourceType, IReadOnlyCollection<Guid> ids, Guid termId, Guid? planId, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToArray();
        if (distinct.Length is 0 or > 100)
            return (null, TimetableFailure.InvalidSelection);

        var items = new List<TimetableData>(distinct.Length);
        foreach (var id in distinct)
        {
            var result = await LoadAuthorizedAsync(resourceType, id, termId, planId, ct);
            if (result.Result is null) return (null, result.Error);
            items.Add(result.Result);
        }
        return (items, null);
    }
}

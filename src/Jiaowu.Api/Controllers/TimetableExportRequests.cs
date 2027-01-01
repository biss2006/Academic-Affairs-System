using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Infrastructure.Timetables;

namespace Jiaowu.Api.Controllers;

public sealed record TimetableBatchExportRequest(
    TimetableResourceType ResourceType,
    [param: Required, MinLength(1), MaxLength(100)] IReadOnlyCollection<Guid> ResourceIds,
    Guid AcademicTermId,
    Guid? SchedulePlanId);

public sealed record VenueDisplayLinkExportRequest(IReadOnlyCollection<Guid> ClassroomIds, IReadOnlyCollection<Guid> BuildingIds);

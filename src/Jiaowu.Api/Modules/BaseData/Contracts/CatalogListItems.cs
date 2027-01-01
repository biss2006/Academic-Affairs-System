using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.BaseData.Contracts;

public sealed record CollegeListItem(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    Guid? CampusId,
    string? CampusName,
    bool IsEnabled,
    int SortOrder);

public sealed record MajorListItem(
    Guid Id,
    string Code,
    string Name,
    Guid CollegeId,
    string CollegeName,
    string DegreeType,
    int SchoolingYears,
    bool IsEnabled,
    int SortOrder);

public sealed record AdministrativeClassListItem(
    Guid Id,
    string Code,
    string Name,
    Guid MajorId,
    string MajorName,
    Guid CollegeId,
    string CollegeName,
    int Grade,
    Guid? CounselorUserId,
    string? CounselorName,
    bool IsEnabled,
    int SortOrder);

public sealed record BuildingListItem(
    Guid Id,
    string Code,
    string Name,
    Guid CampusId,
    string CampusName,
    bool IsEnabled,
    int SortOrder);

public sealed record ClassroomListItem(
    Guid Id,
    string Code,
    string Name,
    Guid BuildingId,
    Guid CampusId,
    string BuildingName,
    string CampusName,
    int Capacity,
    int Floor,
    string RoomType,
    TeachingVenueNature TeachingVenueNature,
    string? Equipment,
    ClassroomAvailabilityStatus AvailabilityStatus,
    bool IsEnabled,
    int SortOrder);

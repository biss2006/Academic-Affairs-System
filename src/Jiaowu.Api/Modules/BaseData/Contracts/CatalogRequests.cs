using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.BaseData.Contracts;

public record CatalogRequest(
    [Required, MaxLength(40)] string Code,
    [Required, MaxLength(100)] string Name,
    int SortOrder = 0,
    bool IsEnabled = true,
    [MaxLength(300)] string? Description = null);

public sealed record CollegeRequest(
    string Code, string Name, int SortOrder, bool IsEnabled,
    Guid? CampusId,
    [MaxLength(50)] string? ShortName)
    : CatalogRequest(Code, Name, SortOrder, IsEnabled);

public sealed record MajorRequest(
    string Code, string Name, int SortOrder, bool IsEnabled,
    Guid CollegeId,
    [Required, MaxLength(30)] string DegreeType,
    [Range(1, 8)] int SchoolingYears)
    : CatalogRequest(Code, Name, SortOrder, IsEnabled);

public sealed record ClassRequest(
    string Code, string Name, int SortOrder, bool IsEnabled,
    Guid MajorId,
    [Range(2000, 2200)] int Grade,
    Guid? CounselorUserId)
    : CatalogRequest(Code, Name, SortOrder, IsEnabled);

public sealed record TermRequest(
    string Code, string Name, bool IsEnabled,
    [Required, MaxLength(20)] string AcademicYear,
    TermSeason Season,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsCurrent)
    : CatalogRequest(Code, Name, 0, IsEnabled);

public sealed record BuildingRequest(
    string Code, string Name, int SortOrder, bool IsEnabled,
    Guid CampusId)
    : CatalogRequest(Code, Name, SortOrder, IsEnabled);

public sealed record ClassroomRequest(
    string Code, string Name, int SortOrder, bool IsEnabled,
    Guid BuildingId,
    [Range(1, 1000)] int Capacity,
    [Range(1, 99)] int Floor,
    [Required, MaxLength(40)] string RoomType,
    TeachingVenueNature TeachingVenueNature,
    [MaxLength(300)] string? Equipment)
    : CatalogRequest(Code, Name, SortOrder, IsEnabled);

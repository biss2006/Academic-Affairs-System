using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Personnel.Contracts;

public sealed record StudentProfileDto(
    string StudentNumber,
    string Name,
    string ClassName,
    string MajorName,
    string CollegeName,
    int EnrollmentYear,
    DateOnly EnrollmentDate,
    StudentStatus Status,
    Gender Gender,
    DateOnly? DateOfBirth,
    string? EnglishName,
    string? IdCardNumber,
    string? Nationality,
    string? Ethnicity,
    string? PoliticalStatus,
    string? NativePlace,
    string? HouseholdAddress,
    string? CurrentAddress,
    string? PostalCode,
    string? Phone,
    string? Email,
    string? Qq,
    string? WeChat,
    string? EmergencyContactName,
    string? EmergencyContactRelationship,
    string? EmergencyContactPhone,
    string? SpecialTags,
    string? SpecialNeeds,
    string? Biography,
    StudentDormitoryInfoDto? Dormitory);

public sealed record StudentDormitoryInfoDto(
    Guid RoomId,
    string BuildingName,
    string RoomNumber,
    int Capacity,
    int OccupantCount,
    string? BedNumber);

public sealed record StudentProfileUpdateRequest(
    Gender Gender,
    DateOnly? DateOfBirth,
    [MaxLength(100)] string? EnglishName,
    [MaxLength(30)] string? IdCardNumber,
    [MaxLength(50)] string? Nationality,
    [MaxLength(50)] string? Ethnicity,
    [MaxLength(50)] string? PoliticalStatus,
    [MaxLength(100)] string? NativePlace,
    [MaxLength(300)] string? HouseholdAddress,
    [MaxLength(300)] string? CurrentAddress,
    [MaxLength(20)] string? PostalCode,
    [MaxLength(30)] string? Phone,
    [EmailAddress, MaxLength(100)] string? Email,
    [MaxLength(30)] string? Qq,
    [MaxLength(60)] string? WeChat,
    [MaxLength(50)] string? EmergencyContactName,
    [MaxLength(30)] string? EmergencyContactRelationship,
    [MaxLength(30)] string? EmergencyContactPhone,
    [MaxLength(300)] string? SpecialTags,
    [MaxLength(1000)] string? SpecialNeeds,
    [MaxLength(1000)] string? Biography);

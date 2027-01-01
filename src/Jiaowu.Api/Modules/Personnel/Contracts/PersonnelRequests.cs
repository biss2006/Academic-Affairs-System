using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Personnel.Contracts;

public sealed record PersonnelQuery(
    int Page = 1,
    int PageSize = 20,
    string? Keyword = null,
    Guid? CollegeId = null,
    Guid? MajorId = null,
    Guid? ClassId = null,
    int? EnrollmentYear = null,
    TeacherStatus? TeacherStatus = null,
    StudentStatus? StudentStatus = null,
    bool? IsArchived = null);

public sealed record TeacherRequest(
    [Required, MaxLength(30)] string TeacherNumber,
    [Required, MaxLength(50)] string Name,
    Gender Gender,
    Guid CollegeId,
    [MaxLength(30)] string? Title,
    TeacherStatus Status,
    DateOnly? HireDate,
    bool IsExternal,
    [MaxLength(30)] string? Phone,
    [EmailAddress, MaxLength(100)] string? Email,
    [MaxLength(500)] string? Notes);

public sealed record StudentRequest(
    [Required, MaxLength(30)] string StudentNumber,
    [Required, MaxLength(50)] string Name,
    Gender Gender,
    Guid AdministrativeClassId,
    [Range(2000, 2200)] int EnrollmentYear,
    DateOnly EnrollmentDate,
    StudentStatus Status,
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
    [MaxLength(1000)] string? Biography,
    [MaxLength(500)] string? Notes);

public sealed record TeacherAccountActivationRequest(
    [Required, MinLength(8), MaxLength(100)] string Password);

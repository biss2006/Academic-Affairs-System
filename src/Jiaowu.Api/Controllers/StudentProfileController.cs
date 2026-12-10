using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.Student)]
[Route("api/student/profile")]
public sealed class StudentProfileController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<StudentProfileDto>> Get(
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var profile = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new StudentProfileDto(
                x.StudentNumber,
                x.Name,
                x.AdministrativeClass!.Name,
                x.AdministrativeClass.Major!.Name,
                x.AdministrativeClass.Major.College!.Name,
                x.EnrollmentYear,
                x.EnrollmentDate,
                x.Status,
                x.Gender,
                x.DateOfBirth,
                x.EnglishName,
                x.IdCardNumber,
                x.Nationality,
                x.Ethnicity,
                x.PoliticalStatus,
                x.NativePlace,
                x.HouseholdAddress,
                x.CurrentAddress,
                x.PostalCode,
                x.Phone,
                x.Email,
                x.Qq,
                x.WeChat,
                x.EmergencyContactName,
                x.EmergencyContactRelationship,
                x.EmergencyContactPhone,
                x.SpecialTags,
                x.SpecialNeeds,
                x.Biography,
                null))
            .SingleOrDefaultAsync(cancellationToken);

        if (profile is null) return NotFound();
        var dormitory = await db.DormitoryOccupancies.AsNoTracking()
            .Where(occupancy => occupancy.Student!.UserId == userId)
            .Select(occupancy => new StudentDormitoryInfoDto(
                occupancy.DormitoryBed!.DormitoryRoomId,
                occupancy.DormitoryBed.DormitoryRoom!.DormitoryBuilding!.Name,
                occupancy.DormitoryBed.DormitoryRoom.RoomNumber,
                occupancy.DormitoryBed.DormitoryRoom.Beds.Count(bed => bed.IsEnabled),
                occupancy.DormitoryBed.DormitoryRoom.Beds.Count(bed => bed.Occupancy != null),
                occupancy.DormitoryBed.BedNumber))
            .SingleOrDefaultAsync(cancellationToken);

        return Ok(profile with { Dormitory = dormitory });
    }

    [HttpPut]
    public async Task<IActionResult> Update(
        StudentProfileUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.SingleOrDefaultAsync(
            x => x.UserId == userId,
            cancellationToken);
        if (student is null) return NotFound();
        if (!Enum.IsDefined(request.Gender)) return BadRequest(new { message = SharedResourceText.Get("StudentProfile.Messages.InvalidGender") });
        if (student.IsArchived)
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("StudentProfile.Messages.SaveFailed"),
                Detail = SharedResourceText.Get("StudentProfile.Messages.StudentArchived"),
                Status = StatusCodes.Status409Conflict
            });

        var before = IdentitySnapshot.FromStudent(student);
        var after = new IdentitySnapshot(request.Gender, request.DateOfBirth,
            Normalize(request.IdCardNumber), Normalize(request.Nationality), Normalize(request.Ethnicity),
            Normalize(request.PoliticalStatus), Normalize(request.NativePlace), NormalizeTags(request.SpecialTags, student.SpecialTags), Normalize(request.SpecialNeeds));
        var changes = IdentityChangeSet.Create(before, after);
        if (changes.Count > 0)
        {
            if (await db.StudentIdentityChanges.AnyAsync(x => x.StudentId == student.Id && x.PendingSlot == "pending", cancellationToken))
                return Conflict(new { message = SharedResourceText.Get("StudentProfile.Messages.PendingIdentityChange") });
            db.StudentIdentityChanges.Add(new StudentIdentityChange
            {
                StudentId = student.Id,
                ChangesJson = JsonSerializer.Serialize(changes)
            });
        }
        student.EnglishName = Normalize(request.EnglishName);
        student.HouseholdAddress = Normalize(request.HouseholdAddress);
        student.CurrentAddress = Normalize(request.CurrentAddress);
        student.PostalCode = Normalize(request.PostalCode);
        student.Phone = Normalize(request.Phone);
        student.Email = Normalize(request.Email);
        student.Qq = Normalize(request.Qq);
        student.WeChat = Normalize(request.WeChat);
        student.EmergencyContactName = Normalize(request.EmergencyContactName);
        student.EmergencyContactRelationship = Normalize(
            request.EmergencyContactRelationship);
        student.EmergencyContactPhone = Normalize(request.EmergencyContactPhone);
        student.Biography = Normalize(request.Biography);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = SharedResourceText.Get("StudentProfile.Messages.RecordChanged") }); }
        catch (DbUpdateException) when (changes.Count > 0)
        {
            if (await db.StudentIdentityChanges.AsNoTracking().AnyAsync(x => x.StudentId == student.Id && x.PendingSlot == "pending", cancellationToken))
                return Conflict(new { message = SharedResourceText.Get("StudentProfile.Messages.PendingIdentityChange") });
            throw;
        }
        await cache.RemoveByTagAsync(AppCacheTags.Analytics, cancellationToken);
        return Ok(new { approvalSubmitted = changes.Count > 0 });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeTags(string? requested, string? existing)
    {
        static string[] Split(string? value) => (value ?? "").Split([',', '，', ';', '；', '、'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return Split(requested).SequenceEqual(Split(existing)) ? existing : Normalize(requested);
    }
}

public sealed record IdentityValueChange(string Field, string? OldValue, string? NewValue);
public sealed record IdentitySnapshot(Gender Gender, DateOnly? DateOfBirth, string? IdCardNumber,
    string? Nationality, string? Ethnicity, string? PoliticalStatus, string? NativePlace, string? SpecialTags, string? SpecialNeeds)
{
    public static IdentitySnapshot FromStudent(Student s) => new(s.Gender, s.DateOfBirth, s.IdCardNumber,
        s.Nationality, s.Ethnicity, s.PoliticalStatus, s.NativePlace, s.SpecialTags, s.SpecialNeeds);
}
public static class IdentityChangeSet
{
    public static List<IdentityValueChange> Create(IdentitySnapshot before, IdentitySnapshot after)
    {
        var result = new List<IdentityValueChange>();
        void Add(string field, string? oldValue, string? newValue)
        { if (oldValue != newValue) result.Add(new(field, oldValue, newValue)); }
        Add("Gender", before.Gender.ToString(), after.Gender.ToString());
        Add("DateOfBirth", before.DateOfBirth?.ToString("yyyy-MM-dd"), after.DateOfBirth?.ToString("yyyy-MM-dd"));
        Add("IdCardNumber", before.IdCardNumber, after.IdCardNumber);
        Add("Nationality", before.Nationality, after.Nationality);
        Add("Ethnicity", before.Ethnicity, after.Ethnicity);
        Add("PoliticalStatus", before.PoliticalStatus, after.PoliticalStatus);
        Add("NativePlace", before.NativePlace, after.NativePlace);
        Add("SpecialTags", before.SpecialTags, after.SpecialTags);
        Add("SpecialNeeds", before.SpecialNeeds, after.SpecialNeeds);
        return result;
    }
}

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

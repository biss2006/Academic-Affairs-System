using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Personnel.Domain;
using Jiaowu.Api.Infrastructure.Caching;
using System.Text.Json;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed class StudentProfileCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope, IAppCache cache)
{
    internal async Task<PeopleResult> Update(
        StudentProfileUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.SingleOrDefaultAsync(
            x => x.UserId == userId,
            cancellationToken);
        if (student is null) return PeopleResult.Missing();
        if (!Enum.IsDefined(request.Gender)) return PeopleResult.Bad(new { message = SharedResourceText.Get("StudentProfile.Messages.InvalidGender") });
        if (student.IsArchived)
            return PeopleResult.Conflict(SharedResourceText.Get("StudentProfile.Messages.StudentArchived"));

        var before = IdentitySnapshot.FromStudent(student);
        var after = new IdentitySnapshot(request.Gender, request.DateOfBirth,
            Normalize(request.IdCardNumber), Normalize(request.Nationality), Normalize(request.Ethnicity),
            Normalize(request.PoliticalStatus), Normalize(request.NativePlace), NormalizeTags(request.SpecialTags, student.SpecialTags), Normalize(request.SpecialNeeds));
        var changes = IdentityChangeSet.Create(before, after);
        if (changes.Count > 0)
        {
            if (await db.StudentIdentityChanges.AnyAsync(x => x.StudentId == student.Id && x.PendingSlot == "pending", cancellationToken))
                return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentProfile.Messages.PendingIdentityChange") });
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
        catch (DbUpdateConcurrencyException) { return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentProfile.Messages.RecordChanged") }); }
        catch (DbUpdateException) when (changes.Count > 0)
        {
            if (await db.StudentIdentityChanges.AsNoTracking().AnyAsync(x => x.StudentId == student.Id && x.PendingSlot == "pending", cancellationToken))
                return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentProfile.Messages.PendingIdentityChange") });
            throw;
        }
        await cache.RemoveByTagAsync(AppCacheTags.Analytics, cancellationToken);
        return PeopleResult.Found(new { approvalSubmitted = changes.Count > 0 });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeTags(string? requested, string? existing)
    {
        static string[] Split(string? value) => (value ?? "").Split([',', '，', ';', '；', '、'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return Split(requested).SequenceEqual(Split(existing)) ? existing : Normalize(requested);
    }
}

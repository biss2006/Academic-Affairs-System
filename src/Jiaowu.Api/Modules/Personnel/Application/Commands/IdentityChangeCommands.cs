using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Personnel.Domain;
using Jiaowu.Api.Infrastructure.Caching;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed class IdentityChangeCommands(AppDbContext db, ICurrentUserDataScope scope, IAppCache cache)
{
    internal async Task<PeopleResult> Review(Guid id, IdentityReviewRequest request, CancellationToken ct)
    {
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment))
            return PeopleResult.Bad(new { message = SharedResourceText.Get("StudentIdentityChanges.Messages.RejectionCommentRequired") });
        var item = await db.StudentIdentityChanges.Include(x => x.Student)!
            .ThenInclude(x => x!.AdministrativeClass)!.ThenInclude(x => x!.Major)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return PeopleResult.Missing();
        if (!scope.Current.CanAccessCollege(item.Student!.AdministrativeClass!.Major!.CollegeId)) return PeopleResult.Forbidden();
        if (item.Status != ApprovalStatus.Submitted) return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentIdentityChanges.Messages.AlreadyReviewed") });
        var student = item.Student;
        if (request.Approved)
        {
            if (student.IsArchived) return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentIdentityChanges.Messages.ArchivedStudentCannotApprove") });
            var changes = IdentityChangeSet.Parse(item.ChangesJson);
            var current = IdentitySnapshot.FromStudent(student);
            var values = new Dictionary<string, string?> {
                ["Gender"] = current.Gender.ToString(), ["DateOfBirth"] = current.DateOfBirth?.ToString("yyyy-MM-dd"),
                ["IdCardNumber"] = current.IdCardNumber, ["Nationality"] = current.Nationality,
                ["Ethnicity"] = current.Ethnicity, ["PoliticalStatus"] = current.PoliticalStatus, ["NativePlace"] = current.NativePlace,
                ["SpecialTags"] = current.SpecialTags, ["SpecialNeeds"] = current.SpecialNeeds
            };
            if (changes.Any(x => !values.TryGetValue(x.Field, out var value) || value != x.OldValue))
                return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentIdentityChanges.Messages.StudentRecordChanged") });
            foreach (var change in changes)
                switch (change.Field)
                {
                    case "Gender": student.Gender = Enum.Parse<Gender>(change.NewValue!); break;
                    case "DateOfBirth": student.DateOfBirth = change.NewValue is null ? null : DateOnly.ParseExact(change.NewValue, "yyyy-MM-dd"); break;
                    case "IdCardNumber": student.IdCardNumber = change.NewValue; break;
                    case "Nationality": student.Nationality = change.NewValue; break;
                    case "Ethnicity": student.Ethnicity = change.NewValue; break;
                    case "PoliticalStatus": student.PoliticalStatus = change.NewValue; break;
                    case "NativePlace": student.NativePlace = change.NewValue; break;
                    case "SpecialTags": student.SpecialTags = change.NewValue; break;
                    case "SpecialNeeds": student.SpecialNeeds = change.NewValue; break;
                    default: return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentIdentityChanges.Messages.UnknownField") });
                }
        }
        item.Status = request.Approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        item.PendingSlot = null;
        item.ReviewComment = request.Comment?.Trim();
        item.ReviewedAt = DateTime.UtcNow;
        item.ReviewedByUserId = scope.Current.UserId;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return PeopleResult.MessageConflict(new { message = SharedResourceText.Get("StudentIdentityChanges.Messages.RequestOrRecordChanged") }); }
        if (request.Approved) await cache.RemoveByTagAsync(AppCacheTags.Analytics, ct);
        return PeopleResult.Saved();
    }
}

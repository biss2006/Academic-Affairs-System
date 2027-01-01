using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed partial class PersonnelCommands
{
    internal async Task<PeopleResult> CreateStudent(
        StudentRequest request,
        CancellationToken cancellationToken)
    {
        var targetClass = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.Id == request.AdministrativeClassId)
            .Select(x => new { x.Id, CollegeId = x.Major!.CollegeId })
            .FirstOrDefaultAsync(cancellationToken);
        if (targetClass is null)
            return PeopleResult.Invalid(SharedResourceText.Get("Personnel.Messages.ClassNotFound"));
        if (!CanAccessCollege(targetClass.CollegeId))
            return PeopleResult.Forbidden();

        var entity = new Student
        {
            StudentNumber = request.StudentNumber.Trim(),
            Name = request.Name.Trim(),
            Gender = request.Gender,
            AdministrativeClassId = request.AdministrativeClassId,
            EnrollmentYear = request.EnrollmentYear,
            EnrollmentDate = request.EnrollmentDate,
            Status = request.Status,
            DateOfBirth = request.DateOfBirth,
            EnglishName = Normalize(request.EnglishName),
            IdCardNumber = Normalize(request.IdCardNumber),
            Nationality = Normalize(request.Nationality),
            Ethnicity = Normalize(request.Ethnicity),
            PoliticalStatus = Normalize(request.PoliticalStatus),
            NativePlace = Normalize(request.NativePlace),
            HouseholdAddress = Normalize(request.HouseholdAddress),
            CurrentAddress = Normalize(request.CurrentAddress),
            PostalCode = Normalize(request.PostalCode),
            Phone = Normalize(request.Phone),
            Email = Normalize(request.Email),
            Qq = Normalize(request.Qq),
            WeChat = Normalize(request.WeChat),
            EmergencyContactName = Normalize(request.EmergencyContactName),
            EmergencyContactRelationship = Normalize(
                request.EmergencyContactRelationship),
            EmergencyContactPhone = Normalize(request.EmergencyContactPhone),
            SpecialTags = Normalize(request.SpecialTags),
            SpecialNeeds = Normalize(request.SpecialNeeds),
            Biography = Normalize(request.Biography),
            Notes = Normalize(request.Notes)
        };
        db.Students.Add(entity);
        return await SaveCreatedAsync(entity.Id, cancellationToken);
    }

    internal async Task<PeopleResult> UpdateStudent(
        Guid id,
        StudentRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Students
            .Include(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null) return PeopleResult.Missing();
        if (!CanAccessCollege(entity.AdministrativeClass!.Major!.CollegeId)) return PeopleResult.Forbidden();

        var targetClass = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.Id == request.AdministrativeClassId)
            .Select(x => new { x.Id, CollegeId = x.Major!.CollegeId })
            .FirstOrDefaultAsync(cancellationToken);
        if (targetClass is null)
            return PeopleResult.Invalid(SharedResourceText.Get("Personnel.Messages.ClassNotFound"));
        if (!CanAccessCollege(targetClass.CollegeId))
            return PeopleResult.Forbidden();

        if (entity.IsArchived) return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.RestoreArchivedBeforeEditing"));
        if (entity.Status != request.Status || entity.AdministrativeClassId != request.AdministrativeClassId)
            return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.StudentStatusOrClassChangeRestricted"));
        entity.StudentNumber = request.StudentNumber.Trim();
        entity.Name = request.Name.Trim();
        entity.Gender = request.Gender;
        entity.AdministrativeClassId = request.AdministrativeClassId;
        entity.EnrollmentYear = request.EnrollmentYear;
        entity.EnrollmentDate = request.EnrollmentDate;
        entity.Status = request.Status;
        entity.DateOfBirth = request.DateOfBirth;
        entity.EnglishName = Normalize(request.EnglishName);
        entity.IdCardNumber = Normalize(request.IdCardNumber);
        entity.Nationality = Normalize(request.Nationality);
        entity.Ethnicity = Normalize(request.Ethnicity);
        entity.PoliticalStatus = Normalize(request.PoliticalStatus);
        entity.NativePlace = Normalize(request.NativePlace);
        entity.HouseholdAddress = Normalize(request.HouseholdAddress);
        entity.CurrentAddress = Normalize(request.CurrentAddress);
        entity.PostalCode = Normalize(request.PostalCode);
        entity.Phone = Normalize(request.Phone);
        entity.Email = Normalize(request.Email);
        entity.Qq = Normalize(request.Qq);
        entity.WeChat = Normalize(request.WeChat);
        entity.EmergencyContactName = Normalize(request.EmergencyContactName);
        entity.EmergencyContactRelationship = Normalize(
            request.EmergencyContactRelationship);
        entity.EmergencyContactPhone = Normalize(request.EmergencyContactPhone);
        entity.SpecialTags = Normalize(request.SpecialTags);
        entity.SpecialNeeds = Normalize(request.SpecialNeeds);
        entity.Biography = Normalize(request.Biography);
        entity.Notes = Normalize(request.Notes);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<PeopleResult> DeleteStudent(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.Students
            .Include(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null) return PeopleResult.Missing();
        if (!CanAccessCollege(entity.AdministrativeClass!.Major!.CollegeId)) return PeopleResult.Forbidden();
        if (entity.UserId.HasValue)
        {
            return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.StudentAccountLinked"));
        }

        if (entity.IsArchived) return PeopleResult.Conflict(SharedResourceText.Get("Personnel.Messages.ArchivedCannotDelete"));
        db.Students.Remove(entity);
        return await SaveNoContentAsync(cancellationToken);
    }
}

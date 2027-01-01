using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Auth;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogCommands(AppDbContext db, IAppCache cache, ICurrentUserDataScope scope)
{
    internal async Task<CatalogResult> CreateCampus(
        CatalogRequest request,
        CancellationToken cancellationToken)
    {
        var entity = new Campus
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Address = request.Description?.Trim(),
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateCampus(
        Guid id,
        CatalogRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Campuses.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        ApplyCatalog(entity, request);
        entity.Address = request.Description?.Trim();
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> CreateCollege(
        CollegeRequest request,
        CancellationToken cancellationToken)
    {
        if (request.CampusId.HasValue &&
            !await db.Campuses.AnyAsync(x => x.Id == request.CampusId, cancellationToken))
        {
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Campus.NotFound"));
        }

        var entity = new College
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            ShortName = request.ShortName?.Trim(),
            CampusId = request.CampusId,
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateCollege(
        Guid id,
        CollegeRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Colleges.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        ApplyCatalog(entity, request);
        entity.ShortName = request.ShortName?.Trim();
        entity.CampusId = request.CampusId;
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> CreateCourseCategory(
        CatalogRequest request,
        CancellationToken cancellationToken)
    {
        var entity = new CourseCategory
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateCourseCategory(
        Guid id,
        CatalogRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.CourseCategories.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        ApplyCatalog(entity, request);
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> CreateMajor(
        MajorRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.Colleges.AnyAsync(x => x.Id == request.CollegeId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.College.NotFound"));

        var entity = new Major
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            CollegeId = request.CollegeId,
            DegreeType = request.DegreeType.Trim(),
            SchoolingYears = request.SchoolingYears,
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateMajor(
        Guid id,
        MajorRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Majors.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        ApplyCatalog(entity, request);
        entity.CollegeId = request.CollegeId;
        entity.DegreeType = request.DegreeType.Trim();
        entity.SchoolingYears = request.SchoolingYears;
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> CreateClass(
        ClassRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.Majors.AnyAsync(x => x.Id == request.MajorId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Major.NotFound"));
        var counselorName = await GetCounselorNameAsync(
            request.CounselorUserId,
            cancellationToken);
        if (request.CounselorUserId.HasValue && counselorName is null)
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Counselor.Unavailable"));
        if (!await CounselorBelongsToMajorCollegeAsync(
                request.CounselorUserId, request.MajorId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Counselor.CollegeMismatch"));

        var entity = new AdministrativeClass
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            MajorId = request.MajorId,
            Grade = request.Grade,
            CounselorUserId = request.CounselorUserId,
            CounselorName = counselorName,
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateClass(
        Guid id,
        ClassRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.AdministrativeClasses.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        var counselorName = await GetCounselorNameAsync(
            request.CounselorUserId,
            cancellationToken);
        if (request.CounselorUserId.HasValue && counselorName is null)
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Counselor.Unavailable"));
        if (!await CounselorBelongsToMajorCollegeAsync(
                request.CounselorUserId, request.MajorId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Counselor.CollegeMismatch"));
        ApplyCatalog(entity, request);
        entity.MajorId = request.MajorId;
        entity.Grade = request.Grade;
        entity.CounselorUserId = request.CounselorUserId;
        entity.CounselorName = counselorName;
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> Delete(
        string kind,
        Guid id,
        CancellationToken cancellationToken)
    {
        object? entity = kind.ToLowerInvariant() switch
        {
            "campuses" => await db.Campuses.FindAsync([id], cancellationToken),
            "colleges" => await db.Colleges.FindAsync([id], cancellationToken),
            "majors" => await db.Majors.FindAsync([id], cancellationToken),
            "classes" => await db.AdministrativeClasses.FindAsync([id], cancellationToken),
            "terms" => await db.AcademicTerms.FindAsync([id], cancellationToken),
            "buildings" => await db.Buildings.FindAsync([id], cancellationToken),
            "classrooms" => await db.Classrooms.FindAsync([id], cancellationToken),
            "course-categories" => await db.CourseCategories.FindAsync([id], cancellationToken),
            _ => null
        };

        if (entity is null) return CatalogResult.Missing();
        if (entity is AcademicTerm { IsCurrent: true })
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.CurrentCannotDelete"));
        if (entity is AcademicTerm { IsArchived: true })
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.ArchivedCannotDelete"));
        db.Remove(entity);
        try
        {
            await SaveAndInvalidateAsync(cancellationToken);
            return new CatalogResult(CatalogStatus.Saved);
        }
        catch (DbUpdateException)
        {
            return new CatalogResult(CatalogStatus.Referenced);
        }
    }

    private async Task<CatalogResult> CreateAsync<TEntity>(
        TEntity entity,
        CancellationToken cancellationToken)
        where TEntity : EntityBase
    {
        db.Add(entity);
        try
        {
            await SaveAndInvalidateAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return new CatalogResult(CatalogStatus.Duplicate);
        }
        return new CatalogResult(CatalogStatus.Created, entity);
    }

    private async Task SaveAndInvalidateAsync(CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        await cache.RemoveByTagAsync(AppCacheTags.BaseData, cancellationToken);
    }

    private async Task<string?> GetCounselorNameAsync(
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue) return null;
        return await db.EnabledCounselors()
            .Where(user => user.Id == userId)
            .Select(x => x.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<bool> CounselorBelongsToMajorCollegeAsync(
        Guid? userId,
        Guid majorId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue) return true;
        var counselorCollegeId = await db.Users.AsNoTracking()
            .Where(x => x.Id == userId.Value)
            .Select(x => x.CollegeId)
            .FirstOrDefaultAsync(cancellationToken);
        if (!counselorCollegeId.HasValue) return true;
        return await db.Majors.AsNoTracking().AnyAsync(
            x => x.Id == majorId && x.CollegeId == counselorCollegeId.Value,
            cancellationToken);
    }

    private static void ApplyCatalog(CatalogEntity entity, CatalogRequest request)
    {
        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.SortOrder = request.SortOrder;
        entity.IsEnabled = request.IsEnabled;
    }
}

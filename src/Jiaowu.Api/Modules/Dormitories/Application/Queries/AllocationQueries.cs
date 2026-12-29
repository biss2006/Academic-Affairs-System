using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class AllocationQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<DormitoryResult> GetUnassignedStudents(Guid? collegeId = null, Guid? majorId = null,
        Guid? classId = null, int[]? grades = null, Guid[]? majorIds = null,
        Guid[]? classIds = null, Gender? gender = null, string? keyword = null, int page = 1, int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 200);
        grades = grades?.Distinct().ToArray();
        majorIds = majorIds?.Distinct().ToArray();
        classIds = classIds?.Distinct().ToArray();
        if (grades?.Length > 100 || majorIds?.Length > 500 || classIds?.Length > 500)
            return new Invalid(SharedResourceText.Get("DormitoryServices.Filters.TooMany"));
        var source = db.Students.AsNoTracking().Where(x => x.Status == StudentStatus.Active &&
            !db.DormitoryOccupancies.Any(occupancy => occupancy.StudentId == x.Id));
        if (collegeId.HasValue) source = source.Where(x => x.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) source = source.Where(x => x.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) source = source.Where(x => x.AdministrativeClassId == classId);
        if (grades?.Length > 0) source = source.WhereIn(grades, x => x.AdministrativeClass!.Grade);
        if (majorIds?.Length > 0) source = source.WhereIn(majorIds, x => x.AdministrativeClass!.MajorId);
        if (classIds?.Length > 0) source = source.WhereIn(classIds, x => x.AdministrativeClassId);
        if (gender.HasValue) source = source.Where(x => x.Gender == gender);
        if (!string.IsNullOrWhiteSpace(keyword)) { keyword = keyword.Trim(); source = source.Where(x => x.StudentNumber.Contains(keyword) || x.Name.Contains(keyword)); }
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.AdministrativeClass!.MajorId).ThenBy(x => x.AdministrativeClassId).ThenBy(x => x.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                x.Gender,
                x.AdministrativeClassId,
                ClassName = x.AdministrativeClass!.Name,
                MajorId = x.AdministrativeClass.MajorId,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeId = x.AdministrativeClass.Major.CollegeId,
                CollegeName = x.AdministrativeClass.Major.College!.Name,
                Grade = x.AdministrativeClass.Grade
            }).ToListAsync(ct);
        return new Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    public async Task<DormitoryResult> GetUnassignedStudentFilterOptions(CancellationToken ct)
    {
        var classes = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.Students.Any(student => student.Status == StudentStatus.Active &&
                !db.DormitoryOccupancies.Any(occupancy => occupancy.StudentId == student.Id)))
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Major!.Name)
            .ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Code,
                x.Grade,
                x.MajorId,
                MajorName = x.Major!.Name
            })
            .ToListAsync(ct);
        var majors = classes
            .GroupBy(x => new { x.MajorId, x.MajorName })
            .Select(x => new { Id = x.Key.MajorId, Name = x.Key.MajorName })
            .OrderBy(x => x.Name)
            .ToList();
        return new Data(new
        {
            Grades = classes.Select(x => x.Grade).Distinct().OrderByDescending(x => x),
            Majors = majors,
            Classes = classes
        });
    }

    public async Task<DormitoryResult> GetAllocationJob(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryAllocationBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.Mode == DormitoryAllocationMode.Automatic &&
                x.CreatedByUserId == scope.Current.UserId, ct);
        if (batch is null) return new Missing();
        AllocationPreviewResult? result = null;
        if (batch.Status == DormitoryAllocationBatchStatus.PreviewReady && !string.IsNullOrWhiteSpace(batch.ResultPayload))
            result = JsonSerializer.Deserialize<AllocationPreviewResult>(batch.ResultPayload);
        return new Data(new
        {
            JobId = batch.Id,
            batch.Status,
            batch.RequestedCount,
            batch.ErrorMessage,
            Assignments = result?.Assignments ?? [],
            Unassigned = result?.Unassigned ?? []
        });
    }
}

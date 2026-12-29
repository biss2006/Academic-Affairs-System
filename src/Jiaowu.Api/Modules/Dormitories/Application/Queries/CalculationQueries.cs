using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class CalculationQueries(AppDbContext db)
{
    public async Task<DormitoryResult> GetCalculationOptions(Guid academicTermId, CancellationToken ct)
    {
        var term = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.Id == academicTermId)
            .Select(x => new { x.Id, x.Name, x.StartDate, x.EndDate, x.IsCurrent })
            .FirstOrDefaultAsync(ct);
        if (term is null) return new Missing();
        var batches = await db.DormitoryHygieneBatches.AsNoTracking()
            .Where(x => x.Status == DormitoryHygieneBatchStatus.Published &&
                        x.InspectionDate >= term.StartDate && x.InspectionDate <= term.EndDate)
            .OrderBy(x => x.InspectionDate).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.InspectionDate,
                x.Inspector,
                ScoreCount = x.Scores.Count,
                AverageScore = x.Scores.Select(s => (decimal?)s.TotalScore).Average(),
                ViolationCount = x.Scores.Count(s => s.IsViolation)
            }).ToListAsync(ct);
        return new Data(new { Term = term, Batches = batches });
    }

    public async Task<DormitoryResult> GetCalculations(Guid? academicTermId = null, int page = 1, int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var source = db.DormitoryHygieneCalculations.AsNoTracking();
        if (academicTermId.HasValue) source = source.Where(x => x.AcademicTermId == academicTermId.Value);
        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.SelectedBatchCount,
                x.StudentCount,
                x.StudentWithoutScoreCount,
                x.StartedAt,
                x.CompletedAt,
                x.ErrorMessage,
                x.CreatedAt,
                CreatedBy = x.CreatedByUser!.DisplayName,
                BatchNames = x.SelectedBatches.OrderBy(b => b.DormitoryHygieneBatch!.InspectionDate)
                    .Select(b => b.DormitoryHygieneBatch!.Name).ToList()
            }).ToListAsync(ct);
        return new Data(new { Items = items, Page = page, PageSize = pageSize, Total = total });
    }

    public async Task<DormitoryResult> GetCalculation(Guid id, string? keyword = null, int page = 1, int pageSize = 50,
        CancellationToken ct = default)
    {
        var calculation = await db.DormitoryHygieneCalculations.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.SelectedBatchCount,
                x.StudentCount,
                x.StudentWithoutScoreCount,
                x.StartedAt,
                x.CompletedAt,
                x.ErrorMessage,
                x.CreatedAt,
                Batches = x.SelectedBatches.OrderBy(b => b.DormitoryHygieneBatch!.InspectionDate).Select(b => new
                {
                    b.DormitoryHygieneBatchId,
                    b.DormitoryHygieneBatch!.Name,
                    b.DormitoryHygieneBatch.InspectionDate
                }).ToList()
            }).FirstOrDefaultAsync(ct);
        if (calculation is null) return new Missing();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 200);
        var source = db.DormitoryHygieneStudentSummaries.AsNoTracking()
            .Where(x => x.DormitoryHygieneCalculationId == id);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Student!.StudentNumber.Contains(keyword) || x.Student.Name.Contains(keyword));
        }
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                x.AverageScore,
                x.ExpectedBatchCount,
                x.IncludedScoreCount,
                x.MissingScoreCount,
                x.ViolationCount
            }).ToListAsync(ct);
        return new Data(new { Calculation = calculation, Results = new { Items = items, Page = page, PageSize = pageSize, Total = total } });
    }
}

using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Queries;

internal sealed class CampusWalletQueries(AppDbContext db, CurrentUserScope current)
{
    public async Task<CampusResult> GetMyWallet(CancellationToken ct)
    {
        var wallet = await db.CampusWalletAccounts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Student!.UserId == current.UserId, ct);
        return CampusResult.Found(new { balance = wallet?.Balance ?? 0m });
    }

    private IQueryable<Student>? Students(string? keyword, int? grade, Guid? collegeId, Guid? majorId, Guid? administrativeClassId)
    {
        var students = db.Students.AsNoTracking().AsQueryable();
        if (current.RestrictedCollegeId is { } restrictedCollegeId)
        {
            if (collegeId.HasValue && collegeId != restrictedCollegeId) return null;
            collegeId = restrictedCollegeId;
        }
        if (collegeId.HasValue) students = students.Where(x => x.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) students = students.Where(x => x.AdministrativeClass!.MajorId == majorId);
        if (administrativeClassId.HasValue) students = students.Where(x => x.AdministrativeClassId == administrativeClassId);
        if (grade.HasValue) students = students.Where(x => x.AdministrativeClass!.Grade == grade);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            students = students.Where(x => x.StudentNumber.Contains(term) || x.Name.Contains(term));
        }
        return students;
    }

    public async Task<CampusResult> GetStudentWallets(
        string? keyword,
        int? grade,
        Guid? collegeId,
        Guid? majorId,
        Guid? administrativeClassId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var students = Students(keyword, grade, collegeId, majorId, administrativeClassId);
        if (students is null) return CampusResult.Forbidden();
        var total = await students.CountAsync(ct);
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var items = await students.OrderBy(x => x.StudentNumber).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id, x.StudentNumber, x.Name,
                CollegeName = x.AdministrativeClass!.Major!.College!.Name,
                MajorName = x.AdministrativeClass.Major.Name,
                ClassName = x.AdministrativeClass.Name,
                Balance = db.CampusWalletAccounts.Where(wallet => wallet.StudentId == x.Id)
                    .Select(wallet => (decimal?)wallet.Balance).FirstOrDefault() ?? 0m,
                LastChangedAt = db.CampusWalletTransactions.Where(transaction => transaction.WalletAccount!.StudentId == x.Id)
                    .OrderByDescending(transaction => transaction.CreatedAt).Select(transaction => (DateTime?)transaction.CreatedAt).FirstOrDefault()
            }).ToListAsync(ct);
        return CampusResult.Found(new PagedResult<object>(items.Cast<object>().ToList(), total, page, pageSize));
    }

    public async Task<CampusResult> GetWalletFilterOptions(CancellationToken ct)
    {
        var classes = db.AdministrativeClasses.AsNoTracking().AsQueryable();
        if (current.RestrictedCollegeId is { } collegeId)
            classes = classes.Where(x => x.Major!.CollegeId == collegeId);
        return CampusResult.Found(new
        {
            colleges = await db.Colleges.AsNoTracking()
                .Where(x => current.RestrictedCollegeId == null || x.Id == current.RestrictedCollegeId)
                .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync(ct),
            majors = await db.Majors.AsNoTracking()
                .Where(x => current.RestrictedCollegeId == null || x.CollegeId == current.RestrictedCollegeId)
                .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.CollegeId }).ToListAsync(ct),
            classes = await classes.OrderBy(x => x.Grade).ThenBy(x => x.Name)
                .Select(x => new { x.Id, x.Name, x.Grade, x.MajorId }).ToListAsync(ct)
        });
    }

    public async Task<List<IReadOnlyList<object?>>?> ExportAsync(string? keyword, int? grade, Guid? collegeId,
        Guid? majorId, Guid? administrativeClassId, CancellationToken ct)
    {
        var students = Students(keyword, grade, collegeId, majorId, administrativeClassId);
        if (students is null) return null;
        var rows = await students.OrderBy(x => x.StudentNumber).Select(x => new { x.StudentNumber, x.Name, CollegeName = x.AdministrativeClass!.Major!.College!.Name, MajorName = x.AdministrativeClass.Major.Name, ClassName = x.AdministrativeClass.Name, Balance = db.CampusWalletAccounts.Where(a => a.StudentId == x.Id).Select(a => (decimal?)a.Balance).FirstOrDefault() ?? 0m }).ToListAsync(ct);
        return rows.Select(x => (IReadOnlyList<object?>)[x.StudentNumber, x.Name, x.CollegeName, x.MajorName, x.ClassName, x.Balance]).ToList();
    }
}

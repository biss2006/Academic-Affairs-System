using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.StudentDisciplines.Application.Queries;

internal sealed class DisciplineQueries(AppDbContext db, CurrentUserScope scope)
{
    private const int ExportLimit = 10_000;
    private readonly DisciplineAccess access = new(db, scope);

    private IQueryable<StudentDiscipline> Filter(string? keyword, StudentDisciplineState? state, string? disciplineType, DateOnly? dateFrom, DateOnly? dateTo)
    {
        var query = access.Records().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword)) { var term = keyword.Trim(); query = query.Where(x => x.Student!.Name.Contains(term) || x.Student.StudentNumber.Contains(term)); }
        if (state.HasValue) query = query.Where(x => x.State == state);
        if (!string.IsNullOrWhiteSpace(disciplineType)) { var type = disciplineType.Trim(); query = query.Where(x => x.DisciplineType.Contains(type)); }
        if (dateFrom.HasValue) query = query.Where(x => x.DecisionDate >= dateFrom.Value);
        if (dateTo.HasValue) query = query.Where(x => x.DecisionDate <= dateTo.Value);
        return query;
    }

    public async Task<DisciplineResult> Types(CancellationToken token) =>
        DisciplineResult.Found(await db.StudentDisciplineTypes.AsNoTracking()
            .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.IsEnabled }).ToListAsync(token));

    public async Task<DisciplineResult> SearchStudents(string? keyword, CancellationToken token)
    {
        keyword = keyword?.Trim();
        if (string.IsNullOrEmpty(keyword) || keyword.Length < 2) return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.SearchTooShort"));
        return DisciplineResult.Found(await access.Students().AsNoTracking().Where(x => !x.IsArchived && (x.StudentNumber.Contains(keyword) || x.Name.Contains(keyword)))
            .OrderBy(x => x.StudentNumber).Take(20).Select(x => new { x.Id, x.StudentNumber, x.Name, ClassName = x.AdministrativeClass!.Name }).ToListAsync(token));
    }

    public async Task<DisciplineResult> List(string? keyword, StudentDisciplineState? state, string? disciplineType,
        DateOnly? dateFrom, DateOnly? dateTo, int page = 1, int pageSize = 20, CancellationToken token = default)
    {
        if (page < 1 || pageSize is < 1 or > 100) return DisciplineResult.Invalid();
        var query = Filter(keyword, state, disciplineType, dateFrom, dateTo);
        var total = await query.CountAsync(token);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id, x.StudentId, x.Student!.StudentNumber, x.Student.Name, ClassName = x.Student.AdministrativeClass!.Name,
                x.DisciplineType, x.State, x.DecisionDate, x.EffectiveDate, x.CreatedAt
            }).ToListAsync(token);
        return DisciplineResult.Found(new { items, total, page, pageSize });
    }

    public async Task<List<IReadOnlyList<object?>>?> ExportRows(string? keyword, StudentDisciplineState? state,
        string? disciplineType, DateOnly? dateFrom, DateOnly? dateTo, CancellationToken token)
    {
        var query = Filter(keyword, state, disciplineType, dateFrom, dateTo);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(ExportLimit + 1)
            .Select(x => new
            {
                x.Student!.StudentNumber, x.Student.Name, ClassName = x.Student.AdministrativeClass!.Name,
                x.DisciplineType, x.State, x.DecisionDate, x.EffectiveDate, x.DecisionNumber, x.DecisionAuthority
            }).ToListAsync(token);
        if (items.Count > ExportLimit) return null;
        return items.Select(x => (IReadOnlyList<object?>)new object?[]
        {
            x.StudentNumber, x.Name, x.ClassName, x.DisciplineType, StateLabel(x.State),
            x.DecisionDate.ToString("yyyy-MM-dd"), x.EffectiveDate.ToString("yyyy-MM-dd"),
            x.DecisionNumber, x.DecisionAuthority
        }).ToList();
    }

    private static string StateLabel(StudentDisciplineState state) =>
        SharedResourceText.Get("Exports.DisciplineState." + (Enum.IsDefined(state) ? state.ToString() : "Unknown"));

    public async Task<DisciplineResult> Detail(Guid id, CancellationToken token)
    {
        var legacyLabel = SharedResourceText.GetDefault("StudentDisciplines.History.BeforeEdit");
        var editLabel = SharedResourceText.Get("StudentDisciplines.History.BeforeEdit");
        var item = await access.Records().AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.StudentId, x.Student!.StudentNumber, x.Student.Name, x.DisciplineType,
                x.Facts, x.Basis, x.DecisionNumber, x.DecisionAuthority, x.DecisionDate,
                x.EffectiveDate, x.State, x.CreatedByUserId, x.SubmittedAt,
                Events = x.Events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
                    .Select(e => new
                    {
                        e.FromState, e.ToState, e.ActorUserId, e.OccurredAt,
                        Comment = e.FromState == e.ToState && (e.Comment == null || e.Comment == legacyLabel)
                            ? editLabel : e.Comment,
                        e.SnapshotJson
                    }).ToList()
            }).SingleOrDefaultAsync(token);
        return item is null ? DisciplineResult.Missing() : DisciplineResult.Found(item);
    }

    public async Task<DisciplineResult> Attachments(Guid id, CancellationToken token)
    {
        if (!await access.Records().AnyAsync(x => x.Id == id, token)) return DisciplineResult.Missing();
        return DisciplineResult.Found(await db.ApprovalAttachments.AsNoTracking()
            .Where(x => x.ApprovalType == "StudentDiscipline" && x.ApprovalId == id)
            .Select(x => new { x.Id, x.FileName, x.Length }).ToListAsync(token));
    }

    public async Task<ApprovalAttachment?> Download(Guid id, Guid attachmentId, CancellationToken token)
    {
        if (!await access.Records().AnyAsync(x => x.Id == id, token)) return null;
        return await db.ApprovalAttachments.AsNoTracking().SingleOrDefaultAsync(x =>
            x.ApprovalType == "StudentDiscipline" && x.ApprovalId == id && x.Id == attachmentId, token);
    }
}

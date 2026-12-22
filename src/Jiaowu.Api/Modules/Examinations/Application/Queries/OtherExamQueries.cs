using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed record OtherExamExport(string Name, DateOnly Date, List<IReadOnlyList<object?>> Rows);

internal sealed class OtherExamQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<ExamResult> GetBatchesAsync(
        string? keyword = null,
        OtherExamBatchStatus? status = null,
        OtherExamMetricKind? metricKind = null,
        DateOnly? examDateFrom = null,
        DateOnly? examDateTo = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<OtherExamBatchCursor>(cursor, out var after)) return new ExamResult(ExamStatus.Invalid, SharedResourceText.Get("OtherExams.Messages.InvalidCursor"));
        var source = db.OtherExamBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                (x.ExamCode != null && x.ExamCode.Contains(keyword)) ||
                x.Name.Contains(keyword) ||
                (x.Organizer != null && x.Organizer.Contains(keyword)));
        }
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        if (metricKind.HasValue) source = source.Where(x => x.MetricKind == metricKind.Value);
        if (examDateFrom.HasValue) source = source.Where(x => x.ExamDate >= examDateFrom.Value);
        if (examDateTo.HasValue) source = source.Where(x => x.ExamDate <= examDateTo.Value);
        var total = await source.CountAsync(ct);
        if (after is not null)
        {
            source = source.Where(x => x.ExamDate < after.ExamDate ||
                (x.ExamDate == after.ExamDate && (x.CreatedAt < after.CreatedAt ||
                    (x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0))));
        }
        var rows = await source.OrderByDescending(x => x.ExamDate).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
        .Take(pageSize + 1)
        .Select(x => new { x.Id, x.ExamCode, x.Name, x.Organizer, x.ExamDate, x.CreatedAt, x.MetricKind, x.MaxScore, x.LevelOptions, x.Status, x.PublicationCount, x.PublishedAt, ResultCount = x.Results.Count })
        .ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return ExamResult.Found(new CursorPagedResult<object>(items, hasMore && last is not null
            ? CursorToken.Encode(new OtherExamBatchCursor(last.ExamDate, last.CreatedAt, last.Id)) : null,
            hasMore, pageSize, total));
    }

    public async Task<ExamResult> LookupStudentAsync(string studentNumber, CancellationToken ct)
    {
        var number = studentNumber?.Trim();
        if (string.IsNullOrEmpty(number)) return ExamResult.Invalid(SharedResourceText.Get("OtherExams.Messages.StudentNumberRequired"));
        var student = await db.Students.AsNoTracking().Where(x => x.StudentNumber == number)
            .Select(x => new { x.Id, x.StudentNumber, x.Name, CollegeName = x.AdministrativeClass!.Major!.College!.Name, ClassName = x.AdministrativeClass!.Name }).FirstOrDefaultAsync(ct);
        return student is null ? new ExamResult(ExamStatus.Missing, Detail: SharedResourceText.Get("OtherExams.Messages.StudentNotFound")) : ExamResult.Found(student);
    }

    public async Task<ExamResult> GetBatchAsync(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null,
        string? cursor = null, int pageSize = 30, CancellationToken ct = default)
    {
        var batch = await db.OtherExamBatches.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.ExamCode, x.Name, x.Organizer, x.ExamDate, x.MetricKind, x.MaxScore, x.LevelOptions, x.Status, x.PublicationCount, x.PublishedAt }).FirstOrDefaultAsync(ct);
        if (batch is null) return ExamResult.Missing();
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<OtherExamResultCursor>(cursor, out var after)) return new ExamResult(ExamStatus.Invalid, SharedResourceText.Get("OtherExams.Messages.InvalidCursor"));
        var source = Results(id, keyword, grade, collegeId, majorId, administrativeClassId);
        var total = await source.CountAsync(ct);
        if (after is not null)
        {
            source = source.Where(x => string.Compare(x.Student!.StudentNumber, after.StudentNumber) > 0 ||
                (x.Student!.StudentNumber == after.StudentNumber && x.Id.CompareTo(after.Id) > 0));
        }
        var rows = await source
            .OrderBy(x => x.Student!.StudentNumber)
            .ThenBy(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new { x.Id, x.StudentId, StudentNumber = x.Student!.StudentNumber, StudentName = x.Student.Name, Grade = x.Student.AdministrativeClass!.Grade, CollegeName = x.Student.AdministrativeClass.Major!.College!.Name, MajorName = x.Student.AdministrativeClass.Major.Name, ClassName = x.Student.AdministrativeClass.Name, x.AttemptNumber, x.Score, x.Level, x.IsPassed, x.Notes }).ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Cast<object>().ToArray();
        var last = rows.Take(pageSize).LastOrDefault();
        return ExamResult.Found(new
        {
            Batch = batch,
            Results = new CursorPagedResult<object>(items,
                hasMore && last is not null ? CursorToken.Encode(new OtherExamResultCursor(last.StudentNumber, last.Id)) : null,
                hasMore, pageSize, total)
        });
    }

    public async Task<ExamResult> GetResultFilterOptionsAsync(Guid id, CancellationToken ct)
    {
        if (!await db.OtherExamBatches.AsNoTracking().AnyAsync(x => x.Id == id, ct)) return ExamResult.Missing();
        var students = db.Students.AsNoTracking()
            .Where(student => db.OtherExamResults.Any(result => result.OtherExamBatchId == id && result.StudentId == student.Id));
        return ExamResult.Found(new
        {
            Grades = await students.Select(x => x.AdministrativeClass!.Grade).Distinct().OrderByDescending(x => x).ToListAsync(ct),
            Colleges = await students.Select(x => new { Id = x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Majors = await students.Select(x => new { Id = x.AdministrativeClass!.MajorId, x.AdministrativeClass.Major!.Name, x.AdministrativeClass.Major.CollegeId }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Classes = await students.Select(x => new { Id = x.AdministrativeClassId, x.AdministrativeClass!.Name, x.AdministrativeClass.Grade, x.AdministrativeClass.MajorId }).Distinct().OrderByDescending(x => x.Grade).ThenBy(x => x.Name).ToListAsync(ct)
        });
    }

    public async Task<OtherExamExport?> ExportResultsAsync(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null,
        CancellationToken ct = default)
    {
        var batch = await db.OtherExamBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return null;
        var source = Results(id, keyword, grade, collegeId, majorId, administrativeClassId);
        var data = await source.OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id).Select(x => new
        {
            x.Student!.StudentNumber, x.Student.Name, Grade = x.Student.AdministrativeClass!.Grade,
            College = x.Student.AdministrativeClass.Major!.College!.Name,
            Major = x.Student.AdministrativeClass.Major.Name, Class = x.Student.AdministrativeClass.Name,
            x.AttemptNumber, x.Score, x.Level, x.IsPassed, x.Notes
        }).ToListAsync(ct);
        var rows = data.Select(x => (IReadOnlyList<object?>)
            [x.StudentNumber, x.Name, x.Grade, x.College, x.Major, x.Class, x.AttemptNumber,
             x.Score, x.Level, x.IsPassed.HasValue ? x.IsPassed.Value ? SharedResourceText.Get("Exports.Values.Pass") : SharedResourceText.Get("Exports.Values.Fail") : null, x.Notes]).ToList();
        return new(batch.ExamCode ?? batch.Name, batch.ExamDate, rows);
    }

    public Task<OtherExamBatch?> TemplateAsync(Guid id, CancellationToken ct) =>
        db.OtherExamBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<ExamResult> MineAsync(CancellationToken ct)
    {
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return ExamResult.Conflict(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"));
        var history = await db.OtherExamResults.AsNoTracking().Where(x => x.StudentId == studentId && x.OtherExamBatch!.Status == OtherExamBatchStatus.Published)
            .OrderByDescending(x => x.OtherExamBatch!.ExamDate).ThenByDescending(x => x.AttemptNumber)
            .Select(x => new { x.Id, ExamCode = x.OtherExamBatch!.ExamCode ?? x.OtherExamBatch.Name, BatchId = x.OtherExamBatchId, ExamName = x.OtherExamBatch.Name, x.OtherExamBatch.ExamDate, x.OtherExamBatch.MetricKind, x.OtherExamBatch.MaxScore, x.OtherExamBatch.LevelOptions, x.AttemptNumber, x.Score, x.Level, x.IsPassed, x.Notes, x.OtherExamBatch.PublishedAt }).ToListAsync(ct);
        var best = history.GroupBy(x => x.ExamCode).Select(g => g.OrderByDescending(x => Rank(x.MetricKind, x.Score, x.Level, x.IsPassed, x.LevelOptions)).ThenByDescending(x => x.ExamDate).First()).ToList();
        return ExamResult.Found(new { Best = best, History = history });
    }

    private IQueryable<OtherExamResult> Results(Guid id, string? keyword, int? grade, Guid? collegeId,
        Guid? majorId, Guid? administrativeClassId)
    {
        var source = db.OtherExamResults.AsNoTracking().Where(x => x.OtherExamBatchId == id);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            source = source.Where(x => x.Student!.StudentNumber.Contains(term) || x.Student.Name.Contains(term));
        }
        if (grade.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        return source;
    }

    private static decimal Rank(OtherExamMetricKind kind, decimal? score, string? level, bool? pass, string? options)
    {
        if (kind == OtherExamMetricKind.Score) return score ?? -1;
        if (kind == OtherExamMetricKind.PassFail) return pass == true ? 1 : 0;
        var levels = (options ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var index = Array.IndexOf(levels, level ?? "");
        return index >= 0 ? levels.Length - index : -1;
    }
}

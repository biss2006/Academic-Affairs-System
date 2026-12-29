using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.PhysicalFitness.Contracts;
using static Jiaowu.Api.Modules.PhysicalFitness.Application.FitnessResult;

namespace Jiaowu.Api.Modules.PhysicalFitness.Application.Queries;

internal sealed class FitnessQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<FitnessResult> GetBatches(
        string? keyword = null,
        PhysicalTestBatchStatus? status = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<PhysicalTestBatchCursor>(cursor, out var after))
            return new InvalidCursor(SharedResourceText.Get("PhysicalFitness.Messages.InvalidCursor"));
        var source = db.PhysicalTestBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Name.Contains(keyword) || x.AcademicYear.Contains(keyword));
        }
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        var total = await source.CountAsync(ct);
        if (after is not null)
        {
            source = source.Where(x => x.TestDate < after.TestDate ||
                x.TestDate == after.TestDate && x.Id.CompareTo(after.Id) < 0);
        }
        var accessibleStudents = db.Students.AsNoTracking().AccessibleTo(scope);
        var rows = await source.OrderByDescending(x => x.TestDate).ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id, x.Name, x.AcademicYear, x.TestDate, x.StandardVersion, x.Status,
                x.PublicationCount, x.PublishedAt,
                RecordCount = x.Records.Count(r => accessibleStudents.Any(s => s.Id == r.StudentId)),
                NormalCount = x.Records.Count(r => r.Status == PhysicalTestRecordStatus.Normal && accessibleStudents.Any(s => s.Id == r.StudentId)),
                ExemptCount = x.Records.Count(r => r.Status == PhysicalTestRecordStatus.Exempt && accessibleStudents.Any(s => s.Id == r.StudentId))
            }).ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Cast<object>().ToList();
        var last = rows.Take(pageSize).LastOrDefault();
        return new Data(new CursorPagedResult<object>(items,
            hasMore && last is not null ? CursorToken.Encode(new PhysicalTestBatchCursor(last.TestDate, last.Id)) : null,
            hasMore, pageSize, total));
    }

    public async Task<FitnessResult> GetRecords(
        Guid id,
        string? keyword = null,
        PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null,
        int? studentGrade = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        bool attentionOnly = false,
        string? cursor = null,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var batch = await db.PhysicalTestBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<PhysicalTestRecordCursor>(cursor, out var after)) return new InvalidCursor(SharedResourceText.Get("PhysicalFitness.Messages.InvalidCursor"));
        var batchRecords = BatchRecords(id);
        var statusDistribution = await batchRecords
            .GroupBy(x => x.Record.Status)
            .Select(x => new { Status = x.Key, Count = x.Count() })
            .ToListAsync(ct);
        var gradeDistribution = await batchRecords
            .Where(x => x.Record.Status == PhysicalTestRecordStatus.Normal && x.Record.Grade.HasValue)
            .GroupBy(x => x.Record.Grade!.Value)
            .Select(x => new { Grade = x.Key, Count = x.Count() })
            .ToListAsync(ct);
        var scoreSummary = await batchRecords
            .Where(x => x.Record.Status == PhysicalTestRecordStatus.Normal && x.Record.TotalScore.HasValue)
            .GroupBy(_ => 1)
            .Select(x => new
            {
                Count = x.Count(),
                AverageScore = x.Average(item => (double)item.Record.TotalScore!.Value),
                HighestScore = x.Max(item => item.Record.TotalScore!.Value),
                PassCount = x.Count(item => item.Record.Grade != PhysicalTestGrade.Fail)
            })
            .FirstOrDefaultAsync(ct);

        var source = Filter(batchRecords, keyword, status, grade, studentGrade, collegeId, majorId, administrativeClassId, attentionOnly);
        var total = await source.CountAsync(ct);
        if (after is not null)
            source = source.Where(x => string.Compare(x.Student.StudentNumber, after.StudentNumber) > 0 ||
                x.Student.StudentNumber == after.StudentNumber && x.Record.Id.CompareTo(after.Id) > 0);
        var rows = await source.OrderBy(x => x.Student.StudentNumber).ThenBy(x => x.Record.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Record.Id, x.Record.StudentId, x.Student.StudentNumber, x.Student.Name,
                Gender = x.Student.Gender,
                CollegeName = x.Student.AdministrativeClass!.Major!.College!.Name,
                ClassName = x.Student.AdministrativeClass.Name,
                x.Record.GradeLevel, x.Record.Status, x.Record.SpecialReason,
                x.Record.StandardScore, x.Record.BonusScore, x.Record.TotalScore,
                x.Record.Grade, x.Record.CalculatedAt, x.Record.Notes,
                Items = x.Record.Items.OrderBy(item => item.ItemCode).Select(item => new
                {
                    item.ItemCode, item.Value, item.Unit, item.Score,
                    item.BonusScore, item.Weight, item.WeightedScore
                }).ToList()
            }).ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Cast<object>().ToList();
        var last = rows.Take(pageSize).LastOrDefault();
        return new Data(new
        {
            Batch = new { batch.Id, batch.Name, batch.AcademicYear, batch.TestDate, batch.StandardVersion, batch.Status, batch.PublicationCount, batch.PublishedAt },
            Summary = new
            {
                TotalCount = statusDistribution.Sum(x => x.Count),
                ScoredCount = scoreSummary?.Count ?? 0,
                AverageScore = scoreSummary is null ? (decimal?)null : Math.Round((decimal)scoreSummary.AverageScore, 1),
                HighestScore = scoreSummary?.HighestScore,
                PassCount = scoreSummary?.PassCount ?? 0,
                PassRate = scoreSummary is null || scoreSummary.Count == 0
                    ? (decimal?)null
                    : Math.Round(scoreSummary.PassCount * 100m / scoreSummary.Count, 1),
                StatusDistribution = statusDistribution.OrderBy(x => x.Status),
                GradeDistribution = gradeDistribution.OrderBy(x => x.Grade)
            },
            Page = new CursorPagedResult<object>(items,
                hasMore && last is not null ? CursorToken.Encode(new PhysicalTestRecordCursor(last.StudentNumber, last.Id)) : null,
                hasMore, pageSize, total)
        });
    }

    public async Task<FitnessResult> GetRecordFilterOptions(Guid id, CancellationToken ct)
    {
        if (!await db.PhysicalTestBatches.AsNoTracking().AnyAsync(x => x.Id == id, ct)) return new Missing();
        var students = db.Students.AsNoTracking().AccessibleTo(scope)
            .Where(student => db.PhysicalTestRecords.Any(record => record.PhysicalTestBatchId == id && record.StudentId == student.Id));
        return new Data(new
        {
            Grades = await students.Select(x => x.AdministrativeClass!.Grade).Distinct().OrderByDescending(x => x).ToListAsync(ct),
            Colleges = await students.Select(x => new { Id = x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Majors = await students.Select(x => new { Id = x.AdministrativeClass!.MajorId, x.AdministrativeClass.Major!.Name, x.AdministrativeClass.Major.CollegeId }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Classes = await students.Select(x => new { Id = x.AdministrativeClassId, x.AdministrativeClass!.Name, x.AdministrativeClass.Grade, x.AdministrativeClass.MajorId }).Distinct().OrderByDescending(x => x.Grade).ThenBy(x => x.Name).ToListAsync(ct)
        });
    }

    public async Task<FitnessResult> LookupStudent(string studentNumber, CancellationToken ct)
    {
        studentNumber = studentNumber.Trim();
        var student = await db.Students.AsNoTracking().AccessibleTo(scope)
            .Where(x => x.StudentNumber == studentNumber)
            .Select(x => new
            {
                x.Id, x.StudentNumber, x.Name, x.Gender, x.EnrollmentYear,
                CollegeName = x.AdministrativeClass!.Major!.College!.Name,
                ClassName = x.AdministrativeClass.Name
            }).FirstOrDefaultAsync(ct);
        return student is null ? new Missing() : new Data(student);
    }

    public async Task<FitnessResult> Mine(CancellationToken ct)
    {
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return new Blocked(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"));
        var records = await db.PhysicalTestRecords.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.PhysicalTestBatch!.Status == PhysicalTestBatchStatus.Published)
            .OrderByDescending(x => x.PhysicalTestBatch!.TestDate)
            .Select(x => new
            {
                x.Id, x.PhysicalTestBatchId, BatchName = x.PhysicalTestBatch!.Name,
                x.PhysicalTestBatch.AcademicYear, x.PhysicalTestBatch.TestDate,
                x.PhysicalTestBatch.StandardVersion, x.Status, x.GradeLevel,
                x.SpecialReason, x.StandardScore, x.BonusScore, x.TotalScore, x.Grade, x.Notes,
                Items = x.Items.OrderBy(item => item.ItemCode).Select(item => new
                {
                    item.ItemCode, item.Value, item.Unit, item.Score,
                    item.BonusScore, item.Weight, item.WeightedScore
                }).ToList()
            }).ToListAsync(ct);
        return new Data(new { Records = records });
    }

    internal async Task<PhysicalTestBatch?> FindBatch(Guid id, CancellationToken ct) =>
        await db.PhysicalTestBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);

    internal async Task<List<IReadOnlyList<object?>>> ExportRows(
        Guid id, string? keyword = null, PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null, int? studentGrade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, bool attentionOnly = false,
        CancellationToken ct = default)
    {
        var source = Filter(BatchRecords(id), keyword, status, grade, studentGrade, collegeId, majorId, administrativeClassId, attentionOnly);
        var data = await source.OrderBy(x => x.Student.StudentNumber).Select(x => new
        {
            x.Student.StudentNumber, x.Student.Name,
            College = x.Student.AdministrativeClass!.Major!.College!.Name,
            Major = x.Student.AdministrativeClass.Major.Name,
            Class = x.Student.AdministrativeClass.Name,
            StudentGrade = x.Student.AdministrativeClass.Grade,
            x.Record.GradeLevel, x.Record.Status, x.Record.StandardScore, x.Record.BonusScore,
            x.Record.TotalScore, x.Record.Grade, x.Record.SpecialReason, x.Record.Notes
        }).ToListAsync(ct);
        return data.Select(x => (IReadOnlyList<object?>)
            [x.StudentNumber, x.Name, x.StudentGrade, x.College, x.Major, x.Class, x.GradeLevel,
             x.Status.ToString(), x.StandardScore, x.BonusScore, x.TotalScore, x.Grade?.ToString(),
             x.SpecialReason, x.Notes]).ToList();
    }

    private sealed class Entry
    {
        public required PhysicalTestRecord Record { get; init; }
        public required Student Student { get; init; }
    }

    private IQueryable<Entry> BatchRecords(Guid id) =>
        from record in db.PhysicalTestRecords.AsNoTracking()
        join student in db.Students.AsNoTracking().AccessibleTo(scope) on record.StudentId equals student.Id
        where record.PhysicalTestBatchId == id
        select new Entry { Record = record, Student = student };

    private static IQueryable<Entry> Filter(IQueryable<Entry> source,
        string? keyword = null, PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null, int? studentGrade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, bool attentionOnly = false)
    {
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            source = source.Where(x => x.Student.StudentNumber.Contains(term) || x.Student.Name.Contains(term));
        }
        if (status.HasValue) source = source.Where(x => x.Record.Status == status.Value);
        if (grade.HasValue) source = source.Where(x => x.Record.Status == PhysicalTestRecordStatus.Normal && x.Record.Grade == grade.Value);
        if (studentGrade.HasValue) source = source.Where(x => x.Student.AdministrativeClass!.Grade == studentGrade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.Student.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.Student.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.Student.AdministrativeClassId == administrativeClassId.Value);
        if (attentionOnly) source = source.Where(x => x.Record.Status != PhysicalTestRecordStatus.Normal || x.Record.Grade == PhysicalTestGrade.Fail);
        return source;
    }
}

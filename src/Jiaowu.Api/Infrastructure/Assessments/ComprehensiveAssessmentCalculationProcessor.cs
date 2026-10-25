using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Assessments;

public sealed class ComprehensiveAssessmentCalculationProcessor(AppDbContext db)
{
    public async Task ProcessAsync(Guid batchId, CancellationToken token)
    {
        var batch = await db.ComprehensiveAssessmentBatches
            .Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == batchId, token);
        if (batch is null) return;
        if (batch.PendingCalculationMode == ComprehensiveAssessmentCalculationMode.Live)
            await ProcessLiveAsync(batch, token);
        else
            await ProcessFinalAsync(batch, token);
    }

    private async Task ProcessLiveAsync(ComprehensiveAssessmentBatch batch, CancellationToken token)
    {
        batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Running;
        batch.LiveCalculationError = null;
        await db.SaveChangesAsync(token);
        try
        {
            var calculation = await CalculateAsync(batch, token);
            await db.ExecuteInRetriableTransactionAsync(
                async transaction =>
                {
                    await db.ComprehensiveAssessmentLiveResults
                        .Where(x => x.ComprehensiveAssessmentBatchId == batch.Id)
                        .ExecuteDeleteAsync(token);
                    foreach (var chunk in calculation.Results.Chunk(500))
                    {
                        var liveResults = chunk.Select(result => new ComprehensiveAssessmentLiveResult
                        {
                            ComprehensiveAssessmentBatchId = batch.Id,
                            StudentId = result.StudentId,
                            EstimatedTotalScore = result.TotalScore,
                            MissingRequiredDimensionCount = result.MissingRequiredDimensionCount,
                            CalculatedAt = calculation.CalculatedAt,
                            Details = result.Details.Select(detail => new ComprehensiveAssessmentLiveResultDetail
                            {
                                ComprehensiveAssessmentDimensionId = detail.ComprehensiveAssessmentDimensionId,
                                SourceStatus = detail.SourceStatus,
                                RawScore = detail.RawScore,
                                WeightedScore = detail.WeightedScore,
                                IsLocked = calculation.LockedVersions.TryGetValue(detail.ComprehensiveAssessmentDimensionId, out _),
                                LockVersion = calculation.LockedVersions.GetValueOrDefault(detail.ComprehensiveAssessmentDimensionId),
                                Explanation = detail.Explanation,
                                SourceSnapshotJson = detail.SourceSnapshotJson
                            }).ToList()
                        }).ToArray();
                        db.ComprehensiveAssessmentLiveResults.AddRange(liveResults);
                        await db.SaveChangesAsync(token);
                    }
                    batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Succeeded;
                    batch.LiveCalculatedAt = calculation.CalculatedAt;
                    await db.SaveChangesAsync(token);
                    await transaction.CommitAsync(token);
                },
                token);
        }
        catch (Exception exception)
        {
            db.ChangeTracker.Clear();
            var error = Truncate(exception.Message);
            await db.ComprehensiveAssessmentBatches.Where(x => x.Id == batch.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LiveCalculationStatus, ComprehensiveAssessmentCalculationStatus.Failed)
                    .SetProperty(x => x.LiveCalculationError, error), CancellationToken.None);
            throw;
        }
    }

    private async Task ProcessFinalAsync(ComprehensiveAssessmentBatch batch, CancellationToken token)
    {
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.Running;
        batch.CalculationError = null;
        await db.SaveChangesAsync(token);
        try
        {
            if (batch.PlanPublishedAt.HasValue)
            {
                var dimensionIds = batch.Scheme!.Dimensions.Select(x => x.Id).ToHashSet();
                var lockedIds = batch.DimensionLocks
                    .Where(x => x.Status == ComprehensiveAssessmentDimensionLockStatus.Locked)
                    .Select(x => x.ComprehensiveAssessmentDimensionId).ToHashSet();
                if (!dimensionIds.IsSubsetOf(lockedIds))
                    throw new InvalidOperationException("所有测评维度锁定后才能生成正式结果。");
            }
            var calculation = await CalculateAsync(batch, token);
            await db.ExecuteInRetriableTransactionAsync(
                async transaction =>
                {
                    await db.ComprehensiveAssessmentResults
                        .Where(x => x.ComprehensiveAssessmentBatchId == batch.Id)
                        .ExecuteDeleteAsync(token);
                    foreach (var chunk in calculation.Results.Chunk(500))
                    {
                        db.ComprehensiveAssessmentResults.AddRange(chunk);
                        await db.SaveChangesAsync(token);
                    }
                    batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.Succeeded;
                    batch.CalculatedAt = calculation.CalculatedAt;
                    await db.SaveChangesAsync(token);
                    await transaction.CommitAsync(token);
                },
                token);
        }
        catch (Exception exception)
        {
            db.ChangeTracker.Clear();
            var error = Truncate(exception.Message);
            await db.ComprehensiveAssessmentBatches.Where(x => x.Id == batch.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.CalculationStatus, ComprehensiveAssessmentCalculationStatus.Failed)
                    .SetProperty(x => x.CalculationError, error), CancellationToken.None);
            throw;
        }
    }

    private async Task<CalculationBundle> CalculateAsync(
        ComprehensiveAssessmentBatch batch, CancellationToken token)
    {
        var dimensions = batch.Scheme!.Dimensions.OrderBy(x => x.SortOrder).ToArray();
        if (dimensions.Length == 0 || dimensions.Sum(x => x.Weight) != 100)
            throw new InvalidOperationException("测评方案维度权重之和必须为 100%。");

        var studentsQuery = db.Students.AsNoTracking()
            .Where(x => !x.IsArchived && (x.Status == StudentStatus.Active || x.Status == StudentStatus.Suspended));
        if (batch.CollegeId.HasValue)
            studentsQuery = studentsQuery.Where(x => x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId);
        var students = await studentsQuery.OrderBy(x => x.StudentNumber)
            .Select(x => new StudentSnapshot(x.Id, x.StudentNumber, x.AdministrativeClassId,
                x.AdministrativeClass!.MajorId, x.AdministrativeClass.Major!.CollegeId))
            .ToListAsync(token);
        var studentIds = students.Select(x => x.Id).ToArray();

        var academic = await LoadAcademicAsync(batch, studentIds, token);
        var physical = await LoadPhysicalAsync(batch, studentIds, token);
        var dormitory = await LoadDormitoryAsync(batch, studentIds, token);
        var attendance = await LoadAttendanceAsync(batch, studentIds, token);
        var declarationRows = await db.ComprehensiveAssessmentDeclarations.AsNoTracking()
            .Where(x => x.ComprehensiveAssessmentBatchId == batch.Id &&
                        x.Status == ComprehensiveAssessmentDeclarationStatus.Approved)
            .Select(x => new
            {
                x.StudentId, DimensionId = x.ComprehensiveAssessmentDimensionId, x.Category,
                Score = x.ApprovedScore ?? x.ClaimedScore,
                CategoryCap = x.Rule != null ? x.Rule.CategoryCap : null
            }).ToListAsync(token);
        var declarationMap = declarationRows
            .GroupBy(x => new { x.StudentId, x.DimensionId })
            .ToDictionary(x => (x.Key.StudentId, x.Key.DimensionId), x =>
            {
                var score = x.GroupBy(item => item.Category).Sum(category =>
                {
                    var total = category.Sum(item => item.Score);
                    var cap = category.Select(item => item.CategoryCap).FirstOrDefault(value => value.HasValue);
                    return cap.HasValue ? Math.Min(total, cap.Value) : total;
                });
                return new DeclarationValue(score, x.Count());
            });
        var lockedRows = await db.ComprehensiveAssessmentDimensionSnapshots.AsNoTracking()
            .Where(x => x.DimensionLock!.ComprehensiveAssessmentBatchId == batch.Id &&
                        x.DimensionLock.Status == ComprehensiveAssessmentDimensionLockStatus.Locked &&
                        x.Version == x.DimensionLock.Version)
            .Select(x => new
            {
                x.StudentId, x.DimensionLock!.ComprehensiveAssessmentDimensionId,
                x.DimensionLock.Version, x.SourceStatus, x.RawScore, x.Explanation, x.SourceSnapshotJson
            }).ToListAsync(token);
        var lockedSources = lockedRows.ToDictionary(
            x => (x.StudentId, x.ComprehensiveAssessmentDimensionId),
            x => new SourceValue(x.RawScore, x.SourceStatus, x.Explanation ?? "已锁定维度快照。", x.SourceSnapshotJson ?? "{}"));
        var lockedVersions = lockedRows.GroupBy(x => x.ComprehensiveAssessmentDimensionId)
            .ToDictionary(x => x.Key, x => x.Max(row => row.Version));

        var now = DateTime.UtcNow;
        var results = new List<ComprehensiveAssessmentResult>(students.Count);
        foreach (var student in students)
        {
            var result = new ComprehensiveAssessmentResult
            {
                ComprehensiveAssessmentBatchId = batch.Id,
                StudentId = student.Id,
                CalculatedAt = now
            };
            foreach (var dimension in dimensions)
            {
                var source = lockedSources.GetValueOrDefault((student.Id, dimension.Id)) ??
                    dimension.SourceType switch
                    {
                        ComprehensiveAssessmentSourceType.Academic => academic.GetValueOrDefault(student.Id),
                        ComprehensiveAssessmentSourceType.PhysicalFitness => physical.GetValueOrDefault(student.Id),
                        ComprehensiveAssessmentSourceType.DormitoryHygiene => dormitory.GetValueOrDefault(student.Id),
                        ComprehensiveAssessmentSourceType.Attendance => attendance.GetValueOrDefault(student.Id),
                        ComprehensiveAssessmentSourceType.Declaration => DeclarationSource(student.Id, dimension, declarationMap),
                        _ => null
                    };
                var status = source?.Status ?? ComprehensiveAssessmentSourceStatus.Missing;
                var raw = source?.Score;
                var weighted = raw.HasValue
                    ? Math.Round(Math.Clamp(raw.Value, 0, dimension.MaxScore) / dimension.MaxScore * dimension.Weight, 2)
                    : 0;
                result.Details.Add(new ComprehensiveAssessmentResultDetail
                {
                    ComprehensiveAssessmentDimensionId = dimension.Id,
                    SourceStatus = status,
                    RawScore = raw,
                    WeightedScore = weighted,
                    Explanation = source?.Explanation ?? "没有可用的正式数据。",
                    SourceSnapshotJson = source?.SnapshotJson
                });
                result.TotalScore += weighted;
                if (dimension.IsRequired && status == ComprehensiveAssessmentSourceStatus.Missing)
                    result.MissingRequiredDimensionCount++;
            }
            result.TotalScore = Math.Round(result.TotalScore, 2);
            results.Add(result);
        }
        ApplyRanks(results, students, dimensions);
        return new CalculationBundle(now, results, lockedVersions);
    }

    private static string Truncate(string value) => value.Length > 2000 ? value[..2000] : value;

    private async Task<Dictionary<Guid, SourceValue>> LoadAcademicAsync(
        ComprehensiveAssessmentBatch batch, Guid[] studentIds, CancellationToken token)
    {
        if (batch.AcademicTermId.HasValue)
        {
            var rows = await db.StudentAcademicTermStatistics.AsNoTracking()
                .Where(x => x.AcademicTermId == batch.AcademicTermId && studentIds.Contains(x.StudentId))
                .Select(x => new { x.StudentId, x.AcademicTermId, x.CourseCount, x.Gpa, x.WeightedAverageScore, x.AverageScore })
                .ToListAsync(token);
            return rows.ToDictionary(x => x.StudentId, x => Source(
                    x.WeightedAverageScore ?? x.AverageScore,
                    $"已发布课程 {x.CourseCount} 门，加权平均分 {x.WeightedAverageScore ?? x.AverageScore:0.##}。",
                    new { x.AcademicTermId, x.CourseCount, x.Gpa, x.WeightedAverageScore, x.AverageScore }));
        }

        var allRows = await db.StudentAcademicStatistics.AsNoTracking()
            .Where(x => studentIds.Contains(x.StudentId))
            .Select(x => new { x.StudentId, x.CourseCount, x.Gpa, x.WeightedAverageScore, x.AverageScore })
            .ToListAsync(token);
        return allRows.ToDictionary(x => x.StudentId, x => Source(
                x.WeightedAverageScore ?? x.AverageScore,
                $"累计已发布课程 {x.CourseCount} 门，加权平均分 {x.WeightedAverageScore ?? x.AverageScore:0.##}。",
                new { x.CourseCount, x.Gpa, x.WeightedAverageScore, x.AverageScore }));
    }

    private async Task<Dictionary<Guid, SourceValue>> LoadPhysicalAsync(
        ComprehensiveAssessmentBatch batch, Guid[] studentIds, CancellationToken token)
    {
        var rows = await db.PhysicalTestRecords.AsNoTracking()
            .Where(x => studentIds.Contains(x.StudentId) &&
                        x.PhysicalTestBatch!.Status == PhysicalTestBatchStatus.Published &&
                        x.PhysicalTestBatch.AcademicYear == batch.AcademicYear)
            .Select(x => new { x.StudentId, x.Status, x.TotalScore, x.SpecialReason,
                BatchId = x.PhysicalTestBatchId, x.PhysicalTestBatch!.TestDate })
            .ToListAsync(token);
        return rows.GroupBy(x => x.StudentId).ToDictionary(x => x.Key, group =>
        {
            var row = group.OrderByDescending(x => x.TestDate).ThenByDescending(x => x.BatchId).First();
            if (row.Status == PhysicalTestRecordStatus.Exempt)
                return new SourceValue(null, ComprehensiveAssessmentSourceStatus.Exempt,
                    row.SpecialReason ?? "体测免测。", JsonSerializer.Serialize(row));
            return new SourceValue(row.TotalScore,
                row.TotalScore.HasValue ? ComprehensiveAssessmentSourceStatus.Available : ComprehensiveAssessmentSourceStatus.Missing,
                row.Status == PhysicalTestRecordStatus.Normal ? $"体测成绩 {row.TotalScore:0.##} 分。" : row.SpecialReason ?? "体测成绩缺失。",
                JsonSerializer.Serialize(row));
        });
    }

    private async Task<Dictionary<Guid, SourceValue>> LoadDormitoryAsync(
        ComprehensiveAssessmentBatch batch, Guid[] studentIds, CancellationToken token)
    {
        if (!batch.AcademicTermId.HasValue) return [];
        var calculationId = await db.DormitoryHygieneCalculations.AsNoTracking()
            .Where(x => x.AcademicTermId == batch.AcademicTermId && x.Status == DormitoryHygieneCalculationStatus.Succeeded)
            .OrderByDescending(x => x.CompletedAt).ThenByDescending(x => x.CreatedAt)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(token);
        if (!calculationId.HasValue) return [];
        var rows = await db.DormitoryHygieneStudentSummaries.AsNoTracking()
            .Where(x => x.DormitoryHygieneCalculationId == calculationId && studentIds.Contains(x.StudentId))
            .Select(x => new { x.StudentId, x.DormitoryHygieneCalculationId, x.AverageScore, x.ExpectedBatchCount, x.IncludedScoreCount, x.MissingScoreCount, x.ViolationCount })
            .ToListAsync(token);
        return rows.ToDictionary(x => x.StudentId, x => Source(x.AverageScore,
                $"纳入 {x.IncludedScoreCount}/{x.ExpectedBatchCount} 次检查，缺失 {x.MissingScoreCount} 次，违纪 {x.ViolationCount} 次。",
                new { x.DormitoryHygieneCalculationId, x.AverageScore, x.ExpectedBatchCount, x.IncludedScoreCount, x.MissingScoreCount, x.ViolationCount }));
    }

    private async Task<Dictionary<Guid, SourceValue>> LoadAttendanceAsync(
        ComprehensiveAssessmentBatch batch, Guid[] studentIds, CancellationToken token)
    {
        if (!batch.AcademicTermId.HasValue) return [];
        var term = await db.AcademicTerms.AsNoTracking().FirstAsync(x => x.Id == batch.AcademicTermId, token);
        var from = term.StartDate.ToDateTime(TimeOnly.MinValue);
        var to = term.EndDate.ToDateTime(TimeOnly.MaxValue);
        var rows = await db.AttendanceRecords.AsNoTracking()
            .Where(x => studentIds.Contains(x.StudentId) &&
                        x.AttendanceSheet!.Status == AttendanceSheetStatus.Submitted &&
                        x.AttendanceSheet.AttendanceDate >= from && x.AttendanceSheet.AttendanceDate <= to &&
                        x.AppealStatus != AttendanceAppealStatus.Pending)
            .GroupBy(x => x.StudentId)
            .Select(group => new
            {
                StudentId = group.Key,
                Count = group.Count(),
                Absent = group.Count(x => x.Status == AttendanceStatus.Absent),
                Late = group.Count(x => x.Status == AttendanceStatus.Late),
                Leave = group.Count(x => x.Status == AttendanceStatus.Leave)
            }).ToListAsync(token);
        return rows.ToDictionary(x => x.StudentId, x => Source(
            Math.Max(0, 100 - x.Absent * 5 - x.Late * 2),
            $"有效考勤 {x.Count} 次，缺勤 {x.Absent} 次，迟到 {x.Late} 次，请假 {x.Leave} 次。",
            x));
    }

    private static SourceValue DeclarationSource(Guid studentId, ComprehensiveAssessmentDimension dimension,
        IReadOnlyDictionary<(Guid StudentId, Guid DimensionId), DeclarationValue> map)
    {
        if (!map.TryGetValue((studentId, dimension.Id), out var row))
            return Source(0, "没有审核通过的加分材料。", new { count = 0 });
        var score = row.Score;
        var count = row.Count;
        return Source(Math.Min(score, dimension.MaxScore), $"审核通过 {count} 项材料，计 {score:0.##} 分。",
            new { count, approvedScore = score });
    }

    private static SourceValue Source(decimal? score, string explanation, object snapshot) =>
        new(score, score.HasValue ? ComprehensiveAssessmentSourceStatus.Available : ComprehensiveAssessmentSourceStatus.Missing,
            explanation, JsonSerializer.Serialize(snapshot));

    private static void ApplyRanks(List<ComprehensiveAssessmentResult> results,
        IReadOnlyList<StudentSnapshot> students, IReadOnlyList<ComprehensiveAssessmentDimension> dimensions)
    {
        var studentMap = students.ToDictionary(x => x.Id);
        var academicId = dimensions.FirstOrDefault(x => x.SourceType == ComprehensiveAssessmentSourceType.Academic)?.Id;
        foreach (var grouping in results.GroupBy(x => studentMap[x.StudentId].ClassId))
            AssignRank(grouping, x => x.ClassRank = x.Rank, academicId, studentMap);
        foreach (var grouping in results.GroupBy(x => studentMap[x.StudentId].MajorId))
            AssignRank(grouping, x => x.MajorRank = x.Rank, academicId, studentMap);
        foreach (var grouping in results.GroupBy(x => studentMap[x.StudentId].CollegeId))
            AssignRank(grouping, x => x.CollegeRank = x.Rank, academicId, studentMap);
    }

    private static void AssignRank(IEnumerable<ComprehensiveAssessmentResult> source,
        Action<RankedResult> assign, Guid? academicId, IReadOnlyDictionary<Guid, StudentSnapshot> students)
    {
        var ordered = source.OrderByDescending(x => x.TotalScore)
            .ThenByDescending(x => academicId.HasValue
                ? x.Details.FirstOrDefault(d => d.ComprehensiveAssessmentDimensionId == academicId)?.RawScore ?? -1
                : -1)
            .ThenBy(x => students[x.StudentId].StudentNumber).ToArray();
        for (var index = 0; index < ordered.Length; index++)
            assign(new RankedResult(ordered[index], index + 1));
    }

    private sealed record StudentSnapshot(Guid Id, string StudentNumber, Guid ClassId, Guid MajorId, Guid CollegeId);
    private sealed record SourceValue(decimal? Score, ComprehensiveAssessmentSourceStatus Status, string Explanation, string SnapshotJson);
    private sealed record DeclarationValue(decimal Score, int Count);
    private sealed record CalculationBundle(
        DateTime CalculatedAt,
        List<ComprehensiveAssessmentResult> Results,
        IReadOnlyDictionary<Guid, int> LockedVersions);
    private sealed record RankedResult(ComprehensiveAssessmentResult Result, int Rank)
    {
        public int? ClassRank { set => Result.ClassRank = value; }
        public int? MajorRank { set => Result.MajorRank = value; }
        public int? CollegeRank { set => Result.CollegeRank = value; }
    }
}

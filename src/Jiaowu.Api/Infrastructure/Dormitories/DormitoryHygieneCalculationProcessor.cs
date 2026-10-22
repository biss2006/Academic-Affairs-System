using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Dormitories;

public sealed class DormitoryHygieneCalculationProcessor(AppDbContext db)
{
    private const int InsertBatchSize = 1000;

    public async Task ProcessAsync(Guid calculationId, CancellationToken cancellationToken)
    {
        var calculation = await db.DormitoryHygieneCalculations.AsNoTracking()
            .Where(x => x.Id == calculationId)
            .Select(x => new { x.Id, x.AcademicTermId, x.Status })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("宿舍卫生汇总任务不存在。");
        if (calculation.Status == DormitoryHygieneCalculationStatus.Succeeded) return;

        await db.DormitoryHygieneCalculations.Where(x => x.Id == calculationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, DormitoryHygieneCalculationStatus.Running)
                .SetProperty(x => x.StartedAt, DateTime.UtcNow)
                .SetProperty(x => x.CompletedAt, (DateTime?)null)
                .SetProperty(x => x.ErrorMessage, (string?)null), cancellationToken);

        var term = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.Id == calculation.AcademicTermId)
            .Select(x => new { x.Id, x.StartDate, x.EndDate })
            .SingleAsync(cancellationToken);
        var batches = await db.DormitoryHygieneCalculationBatches.AsNoTracking()
            .Where(x => x.DormitoryHygieneCalculationId == calculationId)
            .Select(x => new
            {
                x.DormitoryHygieneBatchId,
                x.DormitoryHygieneBatch!.InspectionDate,
                x.DormitoryHygieneBatch.Status
            })
            .OrderBy(x => x.InspectionDate)
            .ThenBy(x => x.DormitoryHygieneBatchId)
            .ToListAsync(cancellationToken);
        if (batches.Count == 0 || batches.Any(x => x.Status != DormitoryHygieneBatchStatus.Published ||
                x.InspectionDate < term.StartDate || x.InspectionDate > term.EndDate))
            throw new InvalidOperationException("所选检查批次已失效、未发布或不属于目标学期，请重新发起计算。");

        var batchIds = batches.Select(x => x.DormitoryHygieneBatchId).ToArray();
        var scores = await db.DormitoryHygieneScores.AsNoTracking()
            .Where(x => batchIds.Contains(x.DormitoryHygieneBatchId))
            .Select(x => new { x.DormitoryHygieneBatchId, x.DormitoryRoomId, x.TotalScore, x.IsViolation })
            .ToListAsync(cancellationToken);
        var scoreByBatchAndRoom = scores.ToDictionary(
            x => (x.DormitoryHygieneBatchId, x.DormitoryRoomId));

        var historyRows = await db.DormitoryStayHistories.AsNoTracking()
            .Where(x => (x.EffectiveDate.HasValue && x.EffectiveDate.Value <= term.EndDate) ||
                        (!x.EffectiveDate.HasValue && x.OccurredAt < term.EndDate.ToDateTime(TimeOnly.MaxValue)))
            .Select(x => new
            {
                x.StudentId, x.Action, x.EffectiveDate, x.OccurredAt,
                RoomId = x.ToBedId.HasValue ? (Guid?)x.ToBed!.DormitoryRoomId : null,
                FromRoomId = x.FromBedId.HasValue ? (Guid?)x.FromBed!.DormitoryRoomId : null
            })
            .ToListAsync(cancellationToken);
        var currentRows = await db.DormitoryOccupancies.AsNoTracking()
            .Where(x => x.CheckInDate <= term.EndDate)
            .Select(x => new { x.StudentId, x.CheckInDate, RoomId = x.DormitoryBed!.DormitoryRoomId })
            .ToListAsync(cancellationToken);

        var staysByStudent = new Dictionary<Guid, List<StayWindow>>();
        foreach (var studentHistory in historyRows.GroupBy(x => x.StudentId))
        {
            var stays = new List<StayWindow>();
            StayWindow? open = null;
            foreach (var row in studentHistory.OrderBy(x => x.EffectiveDate ?? DateOnly.FromDateTime(x.OccurredAt))
                         .ThenBy(x => x.OccurredAt))
            {
                var effectiveDate = row.EffectiveDate ?? DateOnly.FromDateTime(row.OccurredAt);
                if (open is null && stays.Count == 0 && row.FromRoomId.HasValue && effectiveDate > term.StartDate)
                    stays.Add(new StayWindow(row.FromRoomId.Value, term.StartDate) { EndDate = effectiveDate });
                if (open is not null) open.EndDate = effectiveDate;
                open = null;
                if (row.Action is DormitoryStayAction.CheckIn or DormitoryStayAction.Transfer && row.RoomId.HasValue)
                {
                    open = new StayWindow(row.RoomId.Value, effectiveDate);
                    stays.Add(open);
                }
            }
            staysByStudent[studentHistory.Key] = stays;
        }

        foreach (var current in currentRows)
        {
            if (!staysByStudent.TryGetValue(current.StudentId, out var stays))
            {
                stays = [];
                staysByStudent[current.StudentId] = stays;
            }
            var open = stays.LastOrDefault(x => !x.EndDate.HasValue);
            if (open?.RoomId == current.RoomId) continue;
            if (open is not null) open.EndDate = current.CheckInDate;
            stays.Add(new StayWindow(current.RoomId, current.CheckInDate));
        }

        var results = new List<DormitoryHygieneStudentSummary>(staysByStudent.Count);
        foreach (var (studentId, stays) in staysByStudent)
        {
            cancellationToken.ThrowIfCancellationRequested();
            decimal scoreTotal = 0;
            var expectedCount = 0;
            var includedCount = 0;
            var violationCount = 0;
            foreach (var batch in batches)
            {
                var stay = stays.FirstOrDefault(x => batch.InspectionDate >= x.StartDate &&
                    (!x.EndDate.HasValue || batch.InspectionDate < x.EndDate.Value));
                if (stay is null) continue;
                expectedCount++;
                if (!scoreByBatchAndRoom.TryGetValue((batch.DormitoryHygieneBatchId, stay.RoomId), out var score))
                    continue;
                includedCount++;
                scoreTotal += score.TotalScore;
                if (score.IsViolation) violationCount++;
            }
            if (expectedCount == 0) continue;
            results.Add(new DormitoryHygieneStudentSummary
            {
                DormitoryHygieneCalculationId = calculationId,
                AcademicTermId = term.Id,
                StudentId = studentId,
                AverageScore = includedCount == 0 ? null : decimal.Round(scoreTotal / includedCount, 2),
                ExpectedBatchCount = expectedCount,
                IncludedScoreCount = includedCount,
                MissingScoreCount = expectedCount - includedCount,
                ViolationCount = violationCount
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.DormitoryHygieneStudentSummaries
            .Where(x => x.DormitoryHygieneCalculationId == calculationId)
            .ExecuteDeleteAsync(cancellationToken);
        foreach (var chunk in results.Chunk(InsertBatchSize))
        {
            db.DormitoryHygieneStudentSummaries.AddRange(chunk);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }
        var completedAt = DateTime.UtcNow;
        await db.DormitoryHygieneCalculations.Where(x => x.Id == calculationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, DormitoryHygieneCalculationStatus.Succeeded)
                .SetProperty(x => x.StudentCount, results.Count)
                .SetProperty(x => x.StudentWithoutScoreCount, results.Count(x => !x.AverageScore.HasValue))
                .SetProperty(x => x.CompletedAt, completedAt)
                .SetProperty(x => x.ErrorMessage, (string?)null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private sealed class StayWindow(Guid roomId, DateOnly startDate)
    {
        public Guid RoomId { get; } = roomId;
        public DateOnly StartDate { get; } = startDate;
        public DateOnly? EndDate { get; set; }
    }
}

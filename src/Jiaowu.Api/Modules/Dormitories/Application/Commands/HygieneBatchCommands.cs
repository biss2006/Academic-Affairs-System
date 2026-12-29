using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class HygieneBatchCommands(AppDbContext db)
{
    public async Task<DormitoryResult> CreateBatch(CreateDormitoryHygieneBatchRequest request, CancellationToken ct)
    {
        var name = Normalize(request.Name);
        if (name is null || name.Length > 150) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Batch.NameRequired"));
        if (Normalize(request.Inspector)?.Length > 100) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Batch.InspectorMaxLength"));
        var batch = new DormitoryHygieneBatch { Name = name, InspectionDate = request.InspectionDate, Inspector = Normalize(request.Inspector) };
        db.DormitoryHygieneBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return new Data(new { batch.Id });
    }

    public async Task<DormitoryResult> UpdateBatch(Guid id, CreateDormitoryHygieneBatchRequest request,
        CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        var name = Normalize(request.Name);
        if (name is null || name.Length > 150) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Batch.NameRequired"));
        if (Normalize(request.Inspector)?.Length > 100) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Batch.InspectorMaxLength"));
        batch.Name = name;
        batch.InspectionDate = request.InspectionDate;
        batch.Inspector = Normalize(request.Inspector);
        await db.SaveChangesAsync(ct);
        return new Data(new { batch.Id, batch.Status });
    }

    public async Task<DormitoryResult> DeleteBatch(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches
            .Include(x => x.Scores)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (batch.Status == DormitoryHygieneBatchStatus.Published)
            return new Blocked(SharedResourceText.Get("DormitoryHygiene.Batch.PublishedCannotDelete"));
        var scoreCount = batch.Scores.Count;
        db.DormitoryHygieneBatches.Remove(batch);
        await db.SaveChangesAsync(ct);
        return new Data(new { DeletedScoreCount = scoreCount });
    }

    public async Task<DormitoryResult> Publish(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.Include(x => x.Scores).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (batch.Scores.Count == 0) return new Blocked(SharedResourceText.Get("DormitoryHygiene.Batch.NoScoresToPublish"));
        batch.Status = DormitoryHygieneBatchStatus.Published;
        batch.PublicationCount++;
        batch.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return new Data(new { batch.PublicationCount, batch.PublishedAt });
    }
}

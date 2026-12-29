using static Jiaowu.Api.Modules.PhysicalFitness.Domain.FitnessRules;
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

namespace Jiaowu.Api.Modules.PhysicalFitness.Application.Commands;

internal sealed class BatchCommands(AppDbContext db)
{
    public async Task<FitnessResult> CreateBatch(CreatePhysicalTestBatchRequest request, CancellationToken ct)
    {
        var name = Normalize(request.Name);
        var academicYear = Normalize(request.AcademicYear);
        if (name is null || name.Length > 150) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Batch.NameRequired"));
        if (!TryParseAcademicYear(academicYear, out _)) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.InvalidAcademicYear"));
        if (await db.PhysicalTestBatches.AnyAsync(x => x.AcademicYear == academicYear && x.Name == name, ct))
            return new Blocked(SharedResourceText.Get("PhysicalFitness.Messages.BatchNameExists"));
        var batch = new PhysicalTestBatch
        {
            Name = name,
            AcademicYear = academicYear!,
            TestDate = request.TestDate,
            StandardVersion = PhysicalFitnessScoringService.StandardVersion
        };
        db.PhysicalTestBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return new Created(batch.Id);
    }

    public async Task<FitnessResult> Publish(Guid id, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.Include(x => x.Records).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (batch.Records.Count == 0) return new Blocked(SharedResourceText.Get("PhysicalFitness.Messages.NoRecordsToPublish"));
        if (batch.Records.Any(x => x.Status == PhysicalTestRecordStatus.Normal && !x.TotalScore.HasValue))
            return new Blocked(SharedResourceText.Get("PhysicalFitness.Messages.UnscoredRecords"));
        batch.Status = PhysicalTestBatchStatus.Published;
        batch.PublicationCount++;
        batch.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return new Data(new { batch.PublicationCount, batch.PublishedAt });
    }
}

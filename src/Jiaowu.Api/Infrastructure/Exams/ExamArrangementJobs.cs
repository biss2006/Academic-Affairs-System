using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Infrastructure.Exams;

public sealed class ExamArrangementJobProcessor(
    AppDbContext db,
    ExamArrangementService examArrangementService,
    MakeupExamArrangementService makeupExamArrangementService,
    IAppCache cache,
    ILogger<ExamArrangementJobProcessor> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken stoppingToken)
    {
        var command = new ArrangeExamJob(db, examArrangementService, makeupExamArrangementService);
        if (await command.ExecuteAsync(jobId, stoppingToken))
            await ExamJobCache.InvalidateAsync(cache, logger, jobId, stoppingToken);
    }
}

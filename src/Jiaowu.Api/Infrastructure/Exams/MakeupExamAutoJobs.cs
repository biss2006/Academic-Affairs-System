using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Examinations.Application.Queries;

namespace Jiaowu.Api.Infrastructure.Exams;

public sealed class MakeupExamAutoJobProcessor(AppDbContext db, MakeupExamEligibilityService eligibilityService)
{
    public Task ProcessAsync(Guid jobId, CancellationToken stoppingToken) =>
        new GenerateMakeupSessions(db, eligibilityService).ExecuteAsync(jobId, stoppingToken);
}

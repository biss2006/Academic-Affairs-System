using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Commands;

namespace Jiaowu.Api.Infrastructure.Exams;

public sealed class ExamSignInExportJobProcessor(
    AppDbContext db, ILogger<ExamSignInExportJobProcessor> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken stoppingToken)
    {
        var status = await new SignInExportCommands(db).ExecuteAsync(jobId, stoppingToken);
        if (status.HasValue)
            logger.LogInformation("Sign-in export job {JobId} finished with {Status}.", jobId, status);
    }
}

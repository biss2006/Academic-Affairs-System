using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed class ExamJobQueries(AppDbContext db, bool makeup)
{
    public async Task<ExamResult> GenerationAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.MakeupExamAutoJobs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is null) return ExamResult.Missing();
        return ExamResult.Found(new
        {
            job.Id,
            job.MakeupExamPlanId,
            Status = job.Status.ToString(),
            job.TotalCourses,
            job.ProcessedCourses,
            job.CreatedSessions,
            job.EnrolledStudents,
            Messages = !string.IsNullOrEmpty(job.MessagesJson)
                ? System.Text.Json.JsonSerializer.Deserialize<List<string>>(job.MessagesJson)?.Select(ExamJobText.Read)
                : new List<string>(),
            ErrorMessage = ExamJobText.Read(job.ErrorMessage),
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt
        });
    }

    public Task<MakeupExamAutoJob?> ActiveGenerationAsync(Guid id, CancellationToken token) =>
        db.MakeupExamAutoJobs.AsNoTracking()
            .Where(x => x.MakeupExamPlanId == id &&
                (x.Status == MakeupExamAutoJobStatus.Queued || x.Status == MakeupExamAutoJobStatus.Running))
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(token);

    public ExamArrangementKind ArrangementKind => makeup ? ExamArrangementKind.MakeupExam : ExamArrangementKind.FormalExam;
    public ExamPublishJobKind PublishKind => makeup ? ExamPublishJobKind.MakeupExam : ExamPublishJobKind.FormalExam;

    public Task<ExamArrangementJob?> FindActiveArrangementJobAsync(
        Guid planId,
        CancellationToken cancellationToken) =>
        db.ExamArrangementJobs.AsNoTracking()
            .Where(x =>
                x.Kind == ArrangementKind &&
                x.ActivePlanId == planId &&
                (x.Status == ExamArrangementJobStatus.Queued ||
                 x.Status == ExamArrangementJobStatus.Running))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ExamPublishJob?> FindActivePublishJobAsync(
        Guid planId,
        CancellationToken cancellationToken) =>
        db.ExamPublishJobs.AsNoTracking()
            .Where(x =>
                x.Kind == PublishKind &&
                x.ActivePlanId == planId &&
                (x.Status == ExamPublishJobStatus.Queued ||
                 x.Status == ExamPublishJobStatus.Running))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<object?> ArrangementAsync(Guid? jobId, Guid? planId, CancellationToken token)
    {
        var source = db.ExamArrangementJobs.AsNoTracking().Where(x => x.Kind == ArrangementKind);
        var job = jobId.HasValue
            ? await source.SingleOrDefaultAsync(x => x.Id == jobId, token)
            : await source.Where(x => x.PlanId == planId)
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync(token);
        return job is null ? null : ToArrangementJobResponse(job);
    }

    private static object ToArrangementJobResponse(ExamArrangementJob job) => new
    {
        job.Id,
        job.PlanId,
        Kind = job.Kind.ToString(),
        Status = job.Status.ToString(),
        job.TotalSessions,
        job.ProcessedSessions,
        CurrentStep = ExamJobText.Read(job.CurrentStep),
        ResultMessage = ExamJobText.Read(job.ResultMessage),
        ErrorMessage = ExamJobText.Read(job.ErrorMessage),
        job.AssignClassrooms,
        job.AssignInvigilators,
        job.CreatedAt,
        job.StartedAt,
        job.CompletedAt
    };

    public async Task<object?> PublishAsync(Guid? jobId, Guid? planId, CancellationToken token)
    {
        var source = db.ExamPublishJobs.AsNoTracking().Where(x => x.Kind == PublishKind);
        var job = jobId.HasValue
            ? await source.SingleOrDefaultAsync(x => x.Id == jobId, token)
            : await source.Where(x => x.PlanId == planId)
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync(token);
        return job is null ? null : ToPublishJobResponse(job);
    }

    private static object ToPublishJobResponse(ExamPublishJob job) => new
    {
        job.Id,
        job.PlanId,
        Kind = job.Kind.ToString(),
        Status = job.Status.ToString(),
        CurrentStep = ExamJobText.Read(job.CurrentStep),
        ErrorMessage = ExamJobText.Read(job.ErrorMessage),
        job.CreatedAt,
        job.StartedAt,
        job.CompletedAt
    };
}

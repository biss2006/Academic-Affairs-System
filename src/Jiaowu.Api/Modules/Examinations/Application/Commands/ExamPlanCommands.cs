using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class ExamPlanCommands(AppDbContext db, IAppCache cache, ExamPlanQueries queries)
{
    public Task<ExamResult> CreateAsync(ExamPlanRequest request, CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (!await db.AcademicTerms.AnyAsync(
                    x => x.Id == request.AcademicTermId && x.IsEnabled,
                    cancellationToken))
                return ExamResult.Invalid(SharedResourceText.Get("Exams.TermUnavailable"));
            var plan = new ExamPlan
            {
                AcademicTermId = request.AcademicTermId,
                Name = request.Name.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
            };
            db.ExamPlans.Add(plan);
            return ExamResult.Created(plan.Id);
        }, cancellationToken);

    public Task<ExamResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (await queries.FindActiveArrangementJobAsync(id, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.ArrangementRunningCannotDelete"));
            var plan = await db.ExamPlans
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != ExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.DraftCanDelete"));

            var rooms = await db.ExamRooms
                .Where(x => x.ExamPlanId == id)
                .ToListAsync(cancellationToken);
            db.ExamRooms.RemoveRange(rooms);
            db.ExamPlans.Remove(plan);
            return ExamResult.Updated();
        }, cancellationToken, "Exams.Plan.DeleteFailed");
}

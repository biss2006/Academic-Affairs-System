using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.CourseSelection.Contracts;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Commands;

internal abstract record ConfigurationResult
{
    public sealed record Missing : ConfigurationResult;
    public sealed record Invalid(string Detail) : ConfigurationResult;
    public sealed record Conflict(string Detail) : ConfigurationResult;
    public sealed record Created(Guid Id) : ConfigurationResult;
    public sealed record Saved : ConfigurationResult;
}

internal sealed class ConfigurationCommands(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, EnrollmentAccess enrollmentAccess)
{
    // Keep draft checks and changes in the same transaction as competing open/edit operations.
    private async Task<ConfigurationResult> ExecuteAsync(
        Func<Task<ConfigurationResult>> change, CancellationToken cancellationToken)
    {
        try
        {
            return await db.ExecuteInRetriableTransactionAsync(async transaction =>
            {
                db.ChangeTracker.Clear();
                var result = await change();
                if (result is ConfigurationResult.Created or ConfigurationResult.Saved)
                {
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                return result;
            }, cancellationToken, IsolationLevel.Serializable);
        }
        catch (DbUpdateException)
        {
            return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheRecordIsDuplicatedCapacityHasChangedOrRelatedDataIsNoLongerValid"));
        }
    }

    public Task<ConfigurationResult> CreateRound(
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var validation = await ValidateRoundAsync(request, cancellationToken);
            if (validation is not null) return validation;
            var round = new CourseSelectionRound
            {
                AcademicTermId = request.AcademicTermId,
                Name = request.Name.Trim(),
                StartsAt = request.StartsAt.ToUniversalTime(),
                EndsAt = request.EndsAt.ToUniversalTime(),
                WithdrawalEndsAt = request.WithdrawalEndsAt.ToUniversalTime(),
                MaxCredits = request.MaxCredits,
                MaxCourseCount = request.MaxCourseCount,
                Scope = request.Scope,
                EligibleGrades = NormalizeGrades(request.EligibleGrades)
                    .Select(grade => new CourseSelectionRoundGrade { Grade = grade })
                    .ToList(),
                Notes = Normalize(request.Notes)
            };
            db.CourseSelectionRounds.Add(round);
            return new ConfigurationResult.Created(round.Id);
        }, cancellationToken);

    public Task<ConfigurationResult> UpdateRound(
        Guid id,
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var round = await db.CourseSelectionRounds
                .Include(x => x.EligibleGrades)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (round is null) return new ConfigurationResult.Missing();
            if (round.Status != CourseSelectionRoundStatus.Draft)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.OnlyDraftEnrollmentRoundsCanBeEdited"));
            var validation = await ValidateRoundAsync(request, cancellationToken);
            if (validation is not null) return validation;
            if (round.AcademicTermId != request.AcademicTermId &&
                await db.CourseSelectionOfferings.AnyAsync(x => x.CourseSelectionRoundId == id &&
                    x.TeachingTask!.AcademicTermId != request.AcademicTermId, cancellationToken))
                return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheTeachingClassAndEnrollmentRoundMustBelongToTheSameTerm"));

            round.AcademicTermId = request.AcademicTermId;
            round.Name = request.Name.Trim();
            round.StartsAt = request.StartsAt.ToUniversalTime();
            round.EndsAt = request.EndsAt.ToUniversalTime();
            round.WithdrawalEndsAt = request.WithdrawalEndsAt.ToUniversalTime();
            round.MaxCredits = request.MaxCredits;
            round.MaxCourseCount = request.MaxCourseCount;
            round.Scope = request.Scope;
            var requestedGrades = NormalizeGrades(request.EligibleGrades);
            var requestedGradeSet = requestedGrades.ToHashSet();
            db.CourseSelectionRoundGrades.RemoveRange(
                round.EligibleGrades.Where(x => !requestedGradeSet.Contains(x.Grade)));
            foreach (var grade in requestedGrades.Where(grade =>
                         round.EligibleGrades.All(x => x.Grade != grade)))
            {
                round.EligibleGrades.Add(new CourseSelectionRoundGrade
                {
                    CourseSelectionRoundId = round.Id,
                    Grade = grade
                });
            }
            round.Notes = Normalize(request.Notes);
            return new ConfigurationResult.Saved();
        }, cancellationToken);

    public Task<ConfigurationResult> DeleteRound(Guid id, CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var round = await db.CourseSelectionRounds.FindAsync([id], cancellationToken);
            if (round is null) return new ConfigurationResult.Missing();
            if (round.Status != CourseSelectionRoundStatus.Draft)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.OnlyDraftEnrollmentRoundsCanBeDeleted"));
            db.CourseSelectionRounds.Remove(round);
            return new ConfigurationResult.Saved();
        }, cancellationToken);

    public Task<ConfigurationResult> OpenRound(Guid id, CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var round = await db.CourseSelectionRounds
                .Include(x => x.Offerings).ThenInclude(x => x.TeachingTask)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (round is null) return new ConfigurationResult.Missing();
            if (round.Status != CourseSelectionRoundStatus.Draft)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.OnlyDraftEnrollmentRoundsCanBeOpened"));
            if (round.Offerings.Count == 0)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.AddAtLeastOneTeachingClassBeforeOpeningEnrollment"));
            foreach (var offering in round.Offerings)
            {
                var error = ValidateOffering(round, offering.TeachingTask, offering.Capacity);
                if (error is not null) return error;
            }
            round.Status = CourseSelectionRoundStatus.Open;
            return new ConfigurationResult.Saved();
        }, cancellationToken);

    public Task<ConfigurationResult> CreateOffering(
        Guid roundId,
        CourseSelectionOfferingRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var round = await db.CourseSelectionRounds.FindAsync([roundId], cancellationToken);
            if (round is null) return new ConfigurationResult.Missing();
            if (round.Status != CourseSelectionRoundStatus.Draft)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TeachingClassesCannotBeChangedAfterTheEnrollmentRoundOpens"));
            var task = await FindAccessibleTaskAsync(request.TeachingTaskId, cancellationToken);
            var validation = ValidateOffering(round, task, request.Capacity);
            if (validation is not null) return validation;
            var offering = new CourseSelectionOffering
            {
                CourseSelectionRoundId = roundId,
                TeachingTaskId = request.TeachingTaskId,
                Capacity = request.Capacity,
                IsOpenToAll = request.IsOpenToAll,
                Notes = Normalize(request.Notes)
            };
            db.CourseSelectionOfferings.Add(offering);
            return new ConfigurationResult.Created(offering.Id);
        }, cancellationToken);

    public Task<ConfigurationResult> UpdateOffering(
        Guid roundId,
        Guid id,
        CourseSelectionOfferingRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var offering = await enrollmentAccess.ScopedOfferings()
                .Include(x => x.CourseSelectionRound)
                .FirstOrDefaultAsync(
                    x => x.Id == id && x.CourseSelectionRoundId == roundId,
                    cancellationToken);
            if (offering is null) return new ConfigurationResult.Missing();
            if (offering.CourseSelectionRound!.Status != CourseSelectionRoundStatus.Draft)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TeachingClassesCannotBeChangedAfterTheEnrollmentRoundOpens"));
            var task = await FindAccessibleTaskAsync(request.TeachingTaskId, cancellationToken);
            var validation = ValidateOffering(offering.CourseSelectionRound, task, request.Capacity);
            if (validation is not null) return validation;
            offering.TeachingTaskId = request.TeachingTaskId;
            offering.Capacity = request.Capacity;
            offering.IsOpenToAll = request.IsOpenToAll;
            offering.Notes = Normalize(request.Notes);
            return new ConfigurationResult.Saved();
        }, cancellationToken);

    public Task<ConfigurationResult> DeleteOffering(
        Guid roundId,
        Guid id,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var offering = await enrollmentAccess.ScopedOfferings()
                .Include(x => x.CourseSelectionRound)
                .FirstOrDefaultAsync(
                    x => x.Id == id && x.CourseSelectionRoundId == roundId,
                    cancellationToken);
            if (offering is null) return new ConfigurationResult.Missing();
            if (offering.CourseSelectionRound!.Status != CourseSelectionRoundStatus.Draft)
                return new ConfigurationResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TeachingClassesCannotBeChangedAfterTheEnrollmentRoundOpens"));
            db.CourseSelectionOfferings.Remove(offering);
            return new ConfigurationResult.Saved();
        }, cancellationToken);

    private async Task<TeachingTask?> FindAccessibleTaskAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var source = db.TeachingTasks.AsNoTracking().AsQueryable();
        if (scope.Scope != DataScope.All)
        {
            source = source.Where(x =>
                x.Course!.CollegeId == scope.RestrictedCollegeId);
        }
        return await source
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    private static ConfigurationResult? ValidateOffering(
        CourseSelectionRound round,
        TeachingTask? task,
        int capacity)
    {
        if (task is null) return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTeachingClassDoesNotExistOrIsOutsideYourDataScope"));
        if (task.AcademicTermId != round.AcademicTermId)
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheTeachingClassAndEnrollmentRoundMustBelongToTheSameTerm"));
        if (task.Status != TeachingTaskStatus.Published)
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.OnlyPublishedTeachingClassesCanBeOfferedForEnrollment"));
        if (capacity > task.Capacity)
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Messages.CapacityAboveClassLimit", task.Capacity));
        return null;
    }

    private async Task<ConfigurationResult?> ValidateRoundAsync(
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken)
    {
        var startsAt = request.StartsAt.ToUniversalTime();
        var endsAt = request.EndsAt.ToUniversalTime();
        var withdrawalEndsAt = request.WithdrawalEndsAt.ToUniversalTime();
        if (startsAt >= endsAt)
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.EnrollmentMustStartBeforeItEnds"));
        if (withdrawalEndsAt < endsAt)
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheWithdrawalDeadlineCannotBeEarlierThanTheEnrollmentEndTime"));
        if (!Enum.IsDefined(request.Scope))
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheEnrollmentRoundTypeIsInvalid"));
        var eligibleGrades = NormalizeGrades(request.EligibleGrades);
        if (eligibleGrades.Length > 20)
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.AnEnrollmentRoundCanSpecifyAtMost20EligibleYears"));
        if (eligibleGrades.Any(grade => grade is < 2000 or > 2200))
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.EligibleYearsMustBeBetween2000And2200"));
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled,
                cancellationToken))
            return new ConfigurationResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));
        return null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int[] NormalizeGrades(IEnumerable<int>? values) =>
        values?.Distinct().OrderBy(x => x).ToArray() ?? [];
}

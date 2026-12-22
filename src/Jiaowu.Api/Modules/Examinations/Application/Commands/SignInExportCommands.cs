using System.Globalization;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class SignInExportCommands(AppDbContext db)
{
    public Task<ExamResult> EnqueueAsync(
        Guid planId, ExamSignInExportRequest request, Guid userId, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, async () =>
        {
            if (request.StartDate > request.EndDate)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.DateRange.Invalid"));
            if (!await db.ExamPlans.AnyAsync(x => x.Id == planId, token))
                return ExamResult.Missing();

            var filter = new SignInFilter(request.StartDate, request.EndDate, request.BuildingId,
                request.ClassroomId, string.IsNullOrWhiteSpace(request.Keyword) ? null : request.Keyword.Trim(),
                AppCultures.Normalize(CultureInfo.CurrentUICulture.Name));
            var job = new ExamSignInExportJob
            {
                PlanId = planId,
                RequestedByUserId = userId,
                FilterJson = JsonSerializer.Serialize(filter),
                CurrentStep = "Exams.Job.SignInQueued"
            };
            db.ExamSignInExportJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(BackgroundJobKind.ExamSignInExport, job.Id));
            return new ExamResult(ExamStatus.Queued, new ExamJobReceipt(job.Id, job.Status.ToString(),
                SharedResourceText.Get("Exams.Messages.SignatureSheetExportQueued")));
        }, result => result.Status == ExamStatus.Queued, null, token);

    public async Task<ExamSignInExportJobStatus?> ExecuteAsync(Guid id, CancellationToken token)
    {
        await db.ExamSignInExportJobs.Where(x => x.Id == id && x.Status == ExamSignInExportJobStatus.Queued)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, ExamSignInExportJobStatus.Running)
                .SetProperty(x => x.StartedAt, DateTime.UtcNow)
                .SetProperty(x => x.CurrentStep, "Exams.Job.SignInRunning"), token);
        var pending = await db.ExamSignInExportJobs.AsNoTracking()
            .Where(x => x.Id == id && x.Status == ExamSignInExportJobStatus.Running)
            .Select(x => new { x.PlanId, x.RequestedByUserId, x.FilterJson }).SingleOrDefaultAsync(token);
        if (pending is null) return null;

        // Workbook creation is outside the write transaction. Recheck ownership and access before storing bytes.
        var output = await AcademicManagerAccess.IsActiveAsync(db, pending.RequestedByUserId, token)
            ? await GenerateAsync(pending.PlanId, pending.FilterJson, token)
            : (File: (SignInFile?)null, Error: "Exams.Job.ManagerRequired");
        return await CommandTransaction.ExecuteAsync(db, async () =>
        {
            var job = await db.ExamSignInExportJobs.SingleOrDefaultAsync(x =>
                x.Id == id && x.Status == ExamSignInExportJobStatus.Running, token);
            if (job is null) return (ExamSignInExportJobStatus?)null;
            var error = output.Error;
            if (job.PlanId != pending.PlanId || job.FilterJson != pending.FilterJson ||
                job.RequestedByUserId != pending.RequestedByUserId)
                error = "Exams.Job.Invalid";
            else if (!await AcademicManagerAccess.IsActiveAsync(db, job.RequestedByUserId, token))
                error = "Exams.Job.ManagerRequired";
            else if (!await db.ExamPlans.AnyAsync(x => x.Id == job.PlanId, token))
                error = "Exams.Job.Missing";

            var file = error is null ? output.File : null;
            job.Status = file is null ? ExamSignInExportJobStatus.Failed : ExamSignInExportJobStatus.Succeeded;
            job.FileName = file?.Name;
            job.FileBytes = file?.Bytes;
            job.FileSize = file?.Bytes.Length ?? 0;
            job.CurrentStep = file is null ? "Exams.Job.SignInFailed" : "Exams.Job.SignInDone";
            job.ErrorMessage = error;
            job.CompletedAt = DateTime.UtcNow;
            return job.Status;
        }, status => status.HasValue, null, token);
    }

    private async Task<(SignInFile? File, string? Error)> GenerateAsync(Guid planId, string? json, CancellationToken token)
    {
        SignInFilter? filter;
        try
        {
            filter = string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<SignInFilter>(json);
        }
        catch (JsonException)
        {
            return (null, "Exams.Job.Invalid");
        }
        if (filter is null || filter.StartDate > filter.EndDate)
            return (null, "Exams.Job.Invalid");
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture =
                CultureInfo.GetCultureInfo(AppCultures.Normalize(filter.Culture));
            var result = await new SignInQueries(db).ExportAsync(planId, filter, token);
            if (result.Value is SignInFile file) return (file, null);
            if (result.Status == ExamStatus.Missing) return (null, "Exams.Job.Missing");
            return (null, filter.HasConditions ? "Exams.Job.SignInEmpty" : "Exams.Export.NoSessions");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }
}

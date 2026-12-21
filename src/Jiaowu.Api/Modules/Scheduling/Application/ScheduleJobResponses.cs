using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.Scheduling.Application;

internal sealed class ScheduleJobResponses(IStringLocalizer<SharedResource>? localizer)
{
    private string LocalizeConflictReason(string? reason) => reason switch
    {
        "教室" => SharedResourceText.Get(localizer, "Schedules.Conflict.Classroom"),
        "教师" => SharedResourceText.Get(localizer, "Schedules.Conflict.Teacher"),
        "行政班" => SharedResourceText.Get(localizer, "Schedules.Conflict.AdministrativeClass"),
        _ => reason ?? string.Empty
    };

    private string LocalizeStoredScheduleMessage(string message)
    {
        var localized = ScheduleJobText.Read(message);
        if (localized != message) return localized;
        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "en") return message;
        var match = Regex.Match(message, "^“(?<first>.+)”与“(?<second>.+)”存在(?<reason>教室|教师|行政班)冲突。$");
        return match.Success
            ? SharedResourceText.Get(
                localizer,
                "Schedules.Job.Conflict",
                match.Groups["first"].Value,
                match.Groups["second"].Value,
                LocalizeConflictReason(match.Groups["reason"].Value))
            : message;
    }

    public AutomaticScheduleJobResponse ToResponse(AutomaticScheduleJob job)
    {
        IReadOnlyList<string> messages = [];
        if (!string.IsNullOrWhiteSpace(job.MessagesJson))
        {
            messages = JsonSerializer.Deserialize<string[]>(job.MessagesJson) ?? [];
            messages = messages.Select(LocalizeStoredScheduleMessage).ToArray();
        }

        return new(
            job.Id,
            job.SchedulePlanId,
            job.Status,
            job.TotalTasks,
            job.ProcessedTasks,
            job.CreatedEntries,
            job.CompletedTasks,
            job.CurrentGeneration,
            job.TotalGenerations,
            messages,
            job.ErrorMessage is null ? null : LocalizeStoredScheduleMessage(job.ErrorMessage),
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt);
    }

    public SchedulePublishJobResponse ToResponse(SchedulePublishJob job) =>
        new(
            job.Id,
            job.SchedulePlanId,
            job.Status,
            job.TotalSteps,
            job.CompletedSteps,
            SharedResourceText.Get(job.Status switch
            {
                SchedulePublishJobStatus.Queued => "Schedules.Job.Queued",
                SchedulePublishJobStatus.Succeeded => "Schedules.Job.Published",
                SchedulePublishJobStatus.Failed => "Schedules.Job.Failed",
                _ => job.CompletedSteps switch
                {
                    0 => "Schedules.Job.ReadPlan",
                    1 => "Schedules.Job.CheckEntries",
                    2 => "Schedules.Job.CheckTasks",
                    3 => "Schedules.Job.CheckConflicts",
                    _ => "Schedules.Job.Write"
                }
            }),
            job.ErrorMessage is null ? null : LocalizeStoredScheduleMessage(job.ErrorMessage),
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt);
}

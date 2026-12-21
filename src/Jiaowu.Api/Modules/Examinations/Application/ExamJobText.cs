using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Examinations.Application;

internal static class ExamJobText
{
    public static string? Read(string? value) =>
        value is "Exams.Job.ArrangeQueued" or "Exams.Job.PublishQueued" ? SharedResourceText.Get(value) : value;
}

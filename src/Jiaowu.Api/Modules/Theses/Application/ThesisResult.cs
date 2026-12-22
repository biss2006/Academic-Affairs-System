using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Theses.Application;

internal abstract record ThesisResult
{
    internal sealed record Data(object Value) : ThesisResult;
    internal sealed record Invalid(string? Message) : ThesisResult;
    internal sealed record Changed(string Message) : ThesisResult;
    internal sealed record Attachment(ApprovalAttachment Metadata) : ThesisResult;
    internal sealed record Workbook(byte[] Bytes, string Name) : ThesisResult;
    internal sealed record Missing : ThesisResult;
    internal sealed record Denied : ThesisResult;
    internal sealed record Saved : ThesisResult;

    public static ThesisResult Error(string message) => new Invalid(message);
    public static ThesisResult Stale() => new Changed(SharedResourceText.Get("GraduationTheses.Messages.RecordChanged"));
}

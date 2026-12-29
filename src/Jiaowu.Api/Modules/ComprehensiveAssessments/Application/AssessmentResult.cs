namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application;

internal abstract record AssessmentResult
{
    internal sealed record Data(object Value) : AssessmentResult;
    internal sealed record Added(object Value) : AssessmentResult;
    internal sealed record Queued(object Value) : AssessmentResult;
    internal sealed record Workbook(byte[] Bytes, string Name) : AssessmentResult;
    internal sealed record Table(string Title, string[] Headers, IReadOnlyList<IReadOnlyList<object?>> Rows,
        string? Columns, string? Format) : AssessmentResult;
    internal sealed record Invalid(string Detail) : AssessmentResult;
    internal sealed record Blocked(string Detail) : AssessmentResult;
    internal sealed record UploadError(object Value) : AssessmentResult;
    internal sealed record Changed(object Value) : AssessmentResult;
    internal sealed record Saved : AssessmentResult;
    internal sealed record Missing(string? Detail = null) : AssessmentResult;
    internal sealed record Denied : AssessmentResult;
}

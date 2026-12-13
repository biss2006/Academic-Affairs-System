using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Grades.Contracts;

internal sealed record GradeSheetResponse(
    GradeSheetDetail Sheet, bool CanEdit, bool CanReview, bool CanPublish,
    bool CanReviewBatches, bool CanPublishBatches, string NeedsCollegeReview);

internal sealed record GradeSheetDetail(
    Guid Id, Guid TeachingTaskId, string TaskNumber, string TaskName, Guid AcademicTermId,
    string TermName, string CourseCode, string CourseName, Guid CourseCollegeId, string CourseCollegeName,
    decimal Credits, IEnumerable<string> TeacherNames, IEnumerable<string> ClassNames,
    decimal RegularWeight, decimal FinalWeight, GradeEvaluationMethod EvaluationMethod,
    IEnumerable<GradeComponent> Items, GradeSheetStatus Status, string? ReviewComment,
    DateTime? SubmittedAt, DateTime? ReviewedAt, DateTime? PublishedAt,
    int RosterTotal, int RecordTotal, int RecordPage, int RecordPageSize,
    IReadOnlyList<GradeStudentRow> Records, IReadOnlyList<GradeBatchSummary> SubmissionBatches,
    DateTime CreatedAt, DateTime UpdatedAt);

internal sealed record GradeComponent(
    Guid Id, string Name, decimal Weight, GradeItemSourceType SourceType, DateTime? SourceSnapshotAt);

internal sealed record GradeStudentRow(
    Guid Id, Guid StudentId, string StudentNumber, string Name, string ClassName,
    decimal? RegularScore, decimal? FinalScore, IEnumerable<GradeComponentScore> ItemScores,
    IEnumerable<SubmittedScore> ScoreSubmissions, decimal? TotalScore, decimal? GradePoint, GradeResult? Result,
    bool? IsPassed, GradeExamStatus ExamStatus, string? Notes, DateTime? PublishedAt, DateTime UpdatedAt);

internal sealed record GradeComponentScore(Guid GradeItemId, string Name, decimal? Score);
internal sealed record SubmittedScore(
    GradeScoreComponentType ComponentType, Guid GradeItemId, Guid? GradeSubmissionBatchId, DateTime SubmittedAt);
internal sealed record GradeBatchSummary(
    Guid Id, GradeSheetStatus Status, string? ReviewComment, DateTime SubmittedAt, DateTime? ReviewedAt,
    DateTime? PublishedAt, int StudentCount, IEnumerable<GradeBatchStudent> Students);
internal sealed record GradeBatchStudent(Guid GradeRecordId, string StudentNumber, string Name);

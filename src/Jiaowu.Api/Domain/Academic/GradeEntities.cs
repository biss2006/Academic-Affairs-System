using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class GradeSheet : EntityBase, IArchivable
{
    public bool IsArchived { get; set; }
    public DateTime? ArchivedAt { get; set; }
    public Guid? ArchivedByUserId { get; set; }
    [global::System.ComponentModel.DataAnnotations.MaxLength(500)]
    public string? ArchiveReason { get; set; }

    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public decimal RegularWeight { get; set; } = 30;
    public decimal FinalWeight { get; set; } = 70;
    public GradeEvaluationMethod EvaluationMethod { get; set; } =
        GradeEvaluationMethod.Percentage;
    public GradeSheetStatus Status { get; set; } = GradeSheetStatus.Draft;
    public string? ReviewComment { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<GradeRecord> Records { get; set; } = [];
    public ICollection<GradeItem> Items { get; set; } = [];
    public ICollection<GradeSubmissionBatch> SubmissionBatches { get; set; } = [];
}

public sealed class GradeItem : EntityBase
{
    public Guid GradeSheetId { get; set; }
    public GradeSheet? GradeSheet { get; set; }
    public required string Name { get; set; }
    public decimal Weight { get; set; }
    public int SortOrder { get; set; }
    public GradeItemSourceType SourceType { get; set; } =
        GradeItemSourceType.Manual;
    public DateTime? SourceSnapshotAt { get; set; }
    public ICollection<GradeItemScore> Scores { get; set; } = [];
}

public sealed class GradeRecord : EntityBase
{
    public Guid GradeSheetId { get; set; }
    public GradeSheet? GradeSheet { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public decimal? RegularScore { get; set; }
    public decimal? FinalScore { get; set; }
    public decimal? TotalScore { get; set; }
    public decimal? GradePoint { get; set; }
    public GradeResult? Result { get; set; }
    public bool? IsPassed { get; set; }
    public GradeExamStatus ExamStatus { get; set; } = GradeExamStatus.Normal;
    public string? Notes { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<GradeItemScore> ItemScores { get; set; } = [];
    public ICollection<GradeScoreSubmission> ScoreSubmissions { get; set; } = [];
    public ICollection<GradeSubmissionBatchRecord> SubmissionBatches { get; set; } = [];
}

public sealed class GradeItemScore
{
    public Guid GradeRecordId { get; set; }
    public GradeRecord? GradeRecord { get; set; }
    public Guid GradeItemId { get; set; }
    public GradeItem? GradeItem { get; set; }
    public decimal? Score { get; set; }
}

/// <summary>
/// Records one immutable, teacher-submitted score component. A grade sheet can
/// remain editable while selected components for selected students are locked.
/// </summary>
public sealed class GradeScoreSubmission : EntityBase
{
    public Guid GradeRecordId { get; set; }
    public GradeRecord? GradeRecord { get; set; }
    public GradeScoreComponentType ComponentType { get; set; }
    public Guid GradeItemId { get; set; }
    public Guid SubmittedByUserId { get; set; }
    public DateTime SubmittedAt { get; set; }
    public Guid? GradeSubmissionBatchId { get; set; }
    public GradeSubmissionBatch? GradeSubmissionBatch { get; set; }
}

/// <summary>
/// An independently reviewed and published subset of students from one grade
/// sheet, used when individual results must become official ahead of the class.
/// </summary>
public sealed class GradeSubmissionBatch : EntityBase
{
    public Guid GradeSheetId { get; set; }
    public GradeSheet? GradeSheet { get; set; }
    public GradeSheetStatus Status { get; set; } = GradeSheetStatus.Submitted;
    public Guid SubmittedByUserId { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<GradeSubmissionBatchRecord> Records { get; set; } = [];
    public ICollection<GradeScoreSubmission> ScoreSubmissions { get; set; } = [];
}

public sealed class GradeSubmissionBatchRecord
{
    public Guid GradeSubmissionBatchId { get; set; }
    public GradeSubmissionBatch? GradeSubmissionBatch { get; set; }
    public Guid GradeRecordId { get; set; }
    public GradeRecord? GradeRecord { get; set; }
}

/// <summary>
/// Persisted course-result aggregate.  One course/term is materialized at each
/// organizational level so the result-analysis page never aggregates raw
/// grade records on request.
/// </summary>
public sealed class CourseGradeStatistic : EntityBase
{
    public Guid CourseId { get; set; }
    public Guid AcademicTermId { get; set; }
    public CourseGradeStatisticScope Scope { get; set; }
    public Guid? ScopeEntityId { get; set; }
    public int StudentCount { get; set; }
    public int PassedCount { get; set; }
    public int Below60Count { get; set; }
    public int From60To69Count { get; set; }
    public int From70To79Count { get; set; }
    public int From80To89Count { get; set; }
    public int From90To100Count { get; set; }
    public decimal HighestScore { get; set; }
    public decimal AverageScore { get; set; }
    public decimal LowestScore { get; set; }
    public decimal PassRate { get; set; }
    public DateTime CalculatedAt { get; set; }
}

/// <summary>
/// Materialized analysis for one published teaching class. Course/term
/// organizational benchmarks stay in <see cref="CourseGradeStatistic"/>;
/// this table is the grain used for peer-class and historical comparisons.
/// </summary>
public sealed class TeachingTaskGradeStatistic : EntityBase
{
    public Guid GradeSheetId { get; set; }
    public GradeSheet? GradeSheet { get; set; }
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public Guid CourseId { get; set; }
    public Guid AcademicTermId { get; set; }
    public int StudentCount { get; set; }
    public int PassedCount { get; set; }
    public int ExcellentCount { get; set; }
    public decimal HighestScore { get; set; }
    public decimal AverageScore { get; set; }
    public decimal MedianScore { get; set; }
    public decimal LowestScore { get; set; }
    public decimal StandardDeviation { get; set; }
    public decimal PassRate { get; set; }
    public decimal ExcellentRate { get; set; }
    public DateTime CalculatedAt { get; set; }
    public ICollection<TeachingTaskGradeScoreBand> ScoreBands { get; set; } = [];
}

/// <summary>
/// Flexible score-band rows are kept separately so future band definitions do
/// not require widening the teaching-class summary table.
/// </summary>
public sealed class TeachingTaskGradeScoreBand : EntityBase
{
    public Guid TeachingTaskGradeStatisticId { get; set; }
    public TeachingTaskGradeStatistic? TeachingTaskGradeStatistic { get; set; }
    public required string Label { get; set; }
    public decimal LowerBound { get; set; }
    public decimal? UpperBound { get; set; }
    public int StudentCount { get; set; }
    public int SortOrder { get; set; }
}

public enum CourseGradeStatisticScope
{
    AdministrativeClass = 1,
    Major = 2,
    College = 3,
    University = 4
}

public sealed class CourseGradeStatisticsRefreshJob : EntityBase
{
    public Guid GradeSheetId { get; set; }
    public CourseGradeStatisticsRefreshJobStatus Status { get; set; } =
        CourseGradeStatisticsRefreshJobStatus.Queued;
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// Discussion messages for the grade-analytics centre. Anonymous messages still
/// retain their author internally, so the author can remove them and academic
/// administrators can moderate them without exposing the author's identity.
/// </summary>
public sealed class GradeAnalyticsComment : EntityBase
{
    public Guid CourseId { get; set; }
    public Guid? ParentCommentId { get; set; }
    public Guid AuthorUserId { get; set; }
    public bool IsAnonymous { get; set; }
    public required string Content { get; set; }
}

public sealed class GradeAnalyticsCommentReaction : EntityBase
{
    public Guid CommentId { get; set; }
    public Guid UserId { get; set; }
    public GradeAnalyticsCommentReactionType Type { get; set; }
}

public enum GradeAnalyticsCommentReactionType
{
    Like = 1,
    Insightful = 2,
    Agree = 3,
    Hooray = 4,
    Heart = 5,
    Rocket = 6,
    Eyes = 7,
    Laugh = 8
}

/// <summary>
/// Materialized all-term academic metrics for one student. Rankings are derived
/// from this compact table, never by scanning raw grade records on a request.
/// </summary>
public sealed class StudentAcademicStatistic : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public int CourseCount { get; set; }
    public decimal? Gpa { get; set; }
    public decimal? WeightedAverageScore { get; set; }
    public decimal? AverageScore { get; set; }
    public DateTime CalculatedAt { get; set; }
}

/// <summary>
/// Materialized academic metrics for one student in one academic term.
/// </summary>
public sealed class StudentAcademicTermStatistic : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public int CourseCount { get; set; }
    public decimal? Gpa { get; set; }
    public decimal? WeightedAverageScore { get; set; }
    public decimal? AverageScore { get; set; }
    public DateTime CalculatedAt { get; set; }
}

public enum CourseGradeStatisticsRefreshJobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4
}

public enum GradeSheetStatus
{
    Draft = 1,
    Submitted = 2,
    Approved = 3,
    Published = 4,
    Returned = 5
}

public enum GradeExamStatus
{
    Normal = 1,
    Absent = 2,
    Deferred = 3,
    Exempt = 4,
    Makeup = 5,
    Disqualified = 6
}

public enum GradeItemSourceType
{
    Manual = 1,
    ExperimentSummary = 2
}

public enum GradeScoreComponentType
{
    RegularScore = 1,
    GradeItemScore = 2,
    FinalScore = 3,
    FinalEvaluation = 4
}

public enum GradeResult
{
    Pass = 1,
    Fail = 2,
    A = 3,
    B = 4,
    C = 5,
    D = 6,
    E = 7
}

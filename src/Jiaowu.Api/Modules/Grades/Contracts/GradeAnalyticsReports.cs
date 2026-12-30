namespace Jiaowu.Api.Modules.Grades.Contracts;

public sealed record CourseOverview(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    Guid CollegeId,
    string CollegeName,
    int TermCount,
    int TeachingClassCount,
    int StudentCount,
    int PassedCount,
    int ExcellentCount,
    decimal HighestScore,
    decimal AverageScore,
    decimal LowestScore,
    decimal PassRate,
    decimal ExcellentRate,
    DateTime CalculatedAt);

public sealed record CourseTermOverview(
    Guid AcademicTermId,
    string TermName,
    int TeachingClassCount,
    int StudentCount,
    decimal AverageScore,
    decimal PassRate,
    decimal ExcellentRate);

public sealed record CourseStudentOrigin(
    string CollegeName,
    int StudentCount,
    decimal AverageScore,
    decimal PassRate,
    decimal ExcellentRate);

public sealed record CourseTeachingClassOverview(
    Guid GradeSheetId,
    Guid TeachingTaskId,
    string TermName,
    string TaskNumber,
    string TaskName,
    string TeacherNames,
    int StudentCount,
    decimal HighestScore,
    decimal AverageScore,
    decimal MedianScore,
    decimal LowestScore,
    decimal StandardDeviation,
    decimal PassRate,
    decimal ExcellentRate);

public sealed record CourseOverallAnalysisReport(
    CourseOverview Summary,
    IReadOnlyList<ScoreBand> Distribution,
    IReadOnlyList<CourseTermOverview> Terms,
    IReadOnlyList<CourseStudentOrigin> StudentOrigins,
    IReadOnlyList<CourseTeachingClassOverview> TeachingClasses);

public sealed record ScoreBand(
    string Label,
    decimal LowerBound,
    decimal? UpperBound,
    int StudentCount);

public sealed record TeachingClassMetrics(
    int StudentCount,
    int PassedCount,
    int ExcellentCount,
    decimal HighestScore,
    decimal AverageScore,
    decimal MedianScore,
    decimal LowestScore,
    decimal StandardDeviation,
    decimal PassRate,
    decimal ExcellentRate,
    DateTime CalculatedAt,
    IReadOnlyList<ScoreBand> ScoreBands);

public sealed record TeachingClassComparison(
    Guid GradeSheetId,
    Guid TeachingTaskId,
    string TaskNumber,
    string TaskName,
    string TeacherNames,
    string ClassNames,
    int StudentCount,
    decimal HighestScore,
    decimal AverageScore,
    decimal MedianScore,
    decimal LowestScore,
    decimal StandardDeviation,
    decimal PassRate,
    decimal ExcellentRate,
    bool IsSelected);

public sealed record ScopeBenchmark(
    string Scope,
    string Name,
    int StudentCount,
    decimal HighestScore,
    decimal AverageScore,
    decimal LowestScore,
    decimal PassRate);

public sealed record HistoricalSeriesValue(
    int StudentCount,
    decimal AverageScore,
    decimal PassRate,
    decimal ExcellentRate);

public sealed record HistoricalComparison(
    Guid AcademicTermId,
    string TermName,
    int CourseStudentCount,
    decimal CourseAverageScore,
    decimal CoursePassRate,
    decimal CourseExcellentRate,
    HistoricalSeriesValue? Instructor);

public sealed record ComparisonDelta(
    decimal AverageScoreDifference,
    decimal PassRateDifference,
    decimal UniversityAverageScore,
    decimal UniversityPassRate);

public sealed record TeachingClassAnalysisReport(
    bool IsRefreshing,
    Guid GradeSheetId,
    Guid TeachingTaskId,
    string TaskNumber,
    string TaskName,
    string CourseCode,
    string CourseName,
    string TermName,
    TeachingClassMetrics? Summary,
    IReadOnlyList<TeachingClassComparison> PeerTeachingClasses,
    IReadOnlyList<ScopeBenchmark> ScopeBenchmarks,
    IReadOnlyList<HistoricalComparison> History,
    ComparisonDelta? UniversityDelta);

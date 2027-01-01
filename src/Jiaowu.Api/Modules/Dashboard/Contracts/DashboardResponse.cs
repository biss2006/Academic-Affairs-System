namespace Jiaowu.Api.Modules.Dashboard.Contracts;

public sealed record DashboardResponse(
    DashboardAudience Audience,
    DashboardTerm? CurrentTerm,
    DashboardCounts Counts,
    DashboardPending Pending,
    DashboardGreeting Greeting,
    DateTime GeneratedAt);

public sealed record DashboardGreeting(
    string Role,
    string Title,
    string Subtitle,
    string Label,
    string Narrative,
    IReadOnlyList<DashboardGreetingInsight> Insights);

public sealed record DashboardGreetingInsight(
    string Label,
    string Value,
    string Hint,
    string Tone);

public sealed record DashboardAudience(
    string Level,
    string Title,
    string ScopeName,
    string Description);

public sealed record DashboardTerm(
    Guid Id,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate);

public sealed record DashboardCounts(
    int Students,
    int Teachers,
    int Courses,
    int TeachingTasks,
    int PublishedTeachingTasks,
    int ScheduledTeachingTasks,
    int CourseEnrollments,
    int GradeSheets,
    int PublishedGradeSheets,
    int SubmittedGradeSheets,
    int OpenCourseSelectionRounds);

public sealed record DashboardPending(
    int TeacherApplications,
    int GradeSheets,
    int CourseAdjustments,
    int StudentStatusChanges,
    int GradeModifications,
    int ClassroomReservations,
    int GeneralApprovals);

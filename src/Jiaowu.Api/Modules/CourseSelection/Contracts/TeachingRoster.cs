using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.CourseSelection.Contracts;

public sealed record TeachingTaskRoster(
    Guid Id,
    string TaskNumber,
    string TaskName,
    string CourseCode,
    string CourseName,
    int Capacity,
    IReadOnlyList<TeachingTaskRosterStudent> Students)
{
    public int StudentCount => Students.Count;
}

public sealed record TeachingTaskRosterStudent(
    Guid StudentId,
    string StudentNumber,
    string Name,
    string ClassName,
    string MajorName,
    string? Phone,
    string? Email,
    string? WeChat,
    string? EmergencyContactName,
    string? EmergencyContactRelationship,
    string? EmergencyContactPhone,
    string? SpecialTags,
    string? SpecialNeeds,
    DateTime? EnrolledAt,
    string CollegeName,
    int EnrollmentYear,
    Gender Gender);

public sealed record StudentMoodleCourse(
    Guid Id, string TaskNumber, string TaskName, string CourseName, string MoodleCourseUrl);

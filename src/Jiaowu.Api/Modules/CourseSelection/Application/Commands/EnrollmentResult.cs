using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Commands;

internal abstract record EnrollmentResult
{
    public sealed record Missing : EnrollmentResult;
    public sealed record Forbidden : EnrollmentResult;
    public sealed record Invalid(string Detail) : EnrollmentResult;
    public sealed record Conflict(string Detail) : EnrollmentResult;
    public sealed record Enrolled(Guid Id, bool IsRetake) : EnrollmentResult;
    public sealed record Waitlisted(Guid Id, int Position, bool IsRetake) : EnrollmentResult
    {
        public CourseEnrollmentStatus Status => CourseEnrollmentStatus.Waitlisted;
    }
    public sealed record Withdrawn(bool CancelledWaitlist, Guid? PromotedStudentId) : EnrollmentResult;
    public sealed record RosterUpdated(int EnrolledCount) : EnrollmentResult;
    public sealed record Removed(Guid? PromotedStudentId) : EnrollmentResult;
    public sealed record Cancelled : EnrollmentResult;
    public sealed record Closed(int ExpiredWaitlistCount, int NotifiedStudentCount) : EnrollmentResult;
}

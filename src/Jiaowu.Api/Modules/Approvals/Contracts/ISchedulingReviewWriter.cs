using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Approvals.Contracts;

internal interface ISchedulingReviewWriter
{
    void Record(CourseAdjustment item, bool approved, string? comment);
    void Record(ClassroomReservation item, bool approved, string? comment);
}

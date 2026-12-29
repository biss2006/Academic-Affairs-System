using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Approvals.Contracts;

internal interface IDormitoryReviewWriter
{
    void Record(DormitoryApplication application, bool approved, string? comment);
}

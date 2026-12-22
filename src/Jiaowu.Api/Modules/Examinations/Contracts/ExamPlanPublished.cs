using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Examinations.Contracts;

internal sealed record ExamPlanPublished(Guid JobId, Guid PlanId, ExamPublishJobKind Kind);

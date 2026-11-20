using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class ApprovalArchiveSetting : EntityBase
{
    public required string ApprovalType { get; set; }
    public required string DepartmentsJson { get; set; }
}

using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Domain;

internal static class StatusRules
{
    internal static StudentStatus? TargetStatus(StudentStatusChangeType type, StudentStatus status) =>
        type switch
        {
            StudentStatusChangeType.Suspension when status == StudentStatus.Active =>
                StudentStatus.Suspended,
            StudentStatusChangeType.Enlistment when status == StudentStatus.Active =>
                StudentStatus.Retained,
            StudentStatusChangeType.Demotion when status == StudentStatus.Active =>
                StudentStatus.Active,
            StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer when status == StudentStatus.Active =>
                StudentStatus.Active,
            StudentStatusChangeType.Resumption when status is StudentStatus.Suspended or StudentStatus.Retained =>
                StudentStatus.Active,
            StudentStatusChangeType.Withdrawal when status is StudentStatus.Active or StudentStatus.Suspended or StudentStatus.Retained =>
                StudentStatus.Withdrawn,
            _ => (StudentStatus?)null
        };

    internal static bool ValidTargetClass(StudentStatusChangeType type, AdministrativeClass original, AdministrativeClass target) => type switch
    {
        StudentStatusChangeType.Resumption => target.MajorId == original.MajorId,
        StudentStatusChangeType.Demotion => target.MajorId == original.MajorId && target.Grade > original.Grade,
        StudentStatusChangeType.ClassTransfer => target.Id != original.Id && target.MajorId == original.MajorId && target.Grade == original.Grade,
        StudentStatusChangeType.MajorTransfer => target.MajorId != original.MajorId,
        _ => false
    };
}

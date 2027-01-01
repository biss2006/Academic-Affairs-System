using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Facilities.Contracts;

public sealed record ClassroomRepairCreateRequest(
    Guid? ClassroomEquipmentId, ClassroomEquipmentCategory Category,
    [Required, MaxLength(80)] string FaultItem, [Required, MaxLength(2000)] string Description,
    [Required, MaxLength(50)] string ReporterName, [Required, MaxLength(100)] string ReporterContact);
public sealed record ClassroomRepairAssignRequest(Guid AssignedToUserId);
public sealed record ClassroomRepairCompleteRequest([Required, MaxLength(2000)] string RepairResult);
public sealed record ClassroomEquipmentRequest([Required, MaxLength(80)] string Name,
    ClassroomEquipmentCategory Category, [MaxLength(500)] string? Notes);

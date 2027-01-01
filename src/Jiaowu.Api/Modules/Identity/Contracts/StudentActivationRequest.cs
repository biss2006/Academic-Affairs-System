using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Identity.Contracts;

public sealed record StudentActivationRequest(
    [Required, MaxLength(50)] string Name,
    [Required, MaxLength(30)] string StudentNumber,
    Guid CollegeId,
    Guid MajorId,
    [Range(2000, 2200)] int Grade,
    Guid AdministrativeClassId,
    [Required, MinLength(8), MaxLength(100)] string Password,
    [Required, MaxLength(1024)] string ActivationTicket);

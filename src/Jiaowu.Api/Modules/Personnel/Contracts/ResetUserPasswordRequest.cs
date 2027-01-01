using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Personnel.Contracts;

public sealed record ResetUserPasswordRequest(
    [Required,
     MinLength(8),
     MaxLength(100)]
    string NewPassword);

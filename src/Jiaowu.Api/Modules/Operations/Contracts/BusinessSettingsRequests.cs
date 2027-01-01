using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Operations.Contracts;

public sealed record BusinessSettingsRequest(
    [Required, StringLength(100)] string BrandName,
    [Required, StringLength(100)] string InstitutionName,
    [Required, StringLength(200)] string ProductName,
    [Required, StringLength(100)] string ShortName,
    [Required, StringLength(200)] string Tagline,
    [Required, StringLength(500)] string Description,
    [Required, StringLength(100)] string IssuingOffice,
    [Required, StringLength(32)] string DocumentNumberPrefix,
    [Range(1, 180)] int GradeAppealWindowDays);

public sealed record ApprovalTimelinessRequest(bool Enabled);

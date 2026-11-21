using Jiaowu.Api.Domain.Common;
using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Domain.System;

public sealed class BusinessSetting : EntityBase
{
    [MaxLength(100)] public required string BrandName { get; set; }
    [MaxLength(100)] public required string InstitutionName { get; set; }
    [MaxLength(200)] public required string ProductName { get; set; }
    [MaxLength(100)] public required string ShortName { get; set; }
    [MaxLength(200)] public required string Tagline { get; set; }
    [MaxLength(500)] public required string Description { get; set; }
    [MaxLength(100)] public required string IssuingOffice { get; set; }
    [MaxLength(32)] public required string DocumentNumberPrefix { get; set; }
    public int GradeAppealWindowDays { get; set; }
}

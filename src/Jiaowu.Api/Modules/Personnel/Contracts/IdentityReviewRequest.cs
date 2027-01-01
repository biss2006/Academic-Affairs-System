using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Modules.Personnel.Contracts;

public sealed record IdentityReviewRequest(bool Approved, [property: System.ComponentModel.DataAnnotations.MaxLength(1000)] string? Comment);

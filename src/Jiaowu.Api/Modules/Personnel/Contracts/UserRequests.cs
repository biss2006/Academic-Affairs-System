using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Modules.Personnel.Contracts;

public sealed record CreateUserRequest(
    [Required, MaxLength(50)] string UserName,
    [Required, MaxLength(50)] string DisplayName,
    [Required, MinLength(8), MaxLength(100)] string Password,
    [MaxLength(30)] string? StaffNumber,
    Guid? CollegeId,
    [MinLength(1)] string[] Roles,
    Guid[]? CounselorClassIds = null);

public sealed record SetUserStatusRequest(bool IsEnabled);
public sealed record UserListItem(
    Guid Id,
    string UserName,
    string DisplayName,
    string? StaffNumber,
    Guid? CollegeId,
    bool IsEnabled,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<CounselorClassSummary> CounselorClasses);
public sealed record CounselorClassSummary(Guid Id, string Code, string Name, int Grade);
public sealed record CounselorClassOption(
    Guid Id,
    string Code,
    string Name,
    int Grade,
    string MajorName,
    Guid CollegeId,
    string CollegeName,
    Guid? CounselorUserId,
    string? CounselorName);
public sealed record SetRolesRequest(
    [MaxLength(30)] string? StaffNumber,
    Guid? CollegeId,
    [MinLength(1)] string[] Roles,
    Guid[]? CounselorClassIds = null);

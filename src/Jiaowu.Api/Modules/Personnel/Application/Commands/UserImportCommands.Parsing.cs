using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Excel;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed partial class UserImportCommands
{
    private static string[] ParseRoles(ExcelRow row, List<string> errors)
    {
        var roles = row["角色"]
            .Split([',', '，', ';', '；', '、'], StringSplitOptions.RemoveEmptyEntries |
                                                  StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (roles.Length == 0)
            errors.Add(SharedResourceText.Get("Users.Import.RoleRequired", row.RowNumber));
        var invalid = roles.Except(SystemRoles.All, StringComparer.OrdinalIgnoreCase).ToArray();
        if (invalid.Length > 0)
            errors.Add(SharedResourceText.Get("Users.Import.InvalidRoles", row.RowNumber, string.Join("、", invalid)));
        return roles;
    }

    private static bool ParseEnabled(ExcelRow row, List<string> errors)
    {
        var value = row["状态"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Enabled") || value is "启用" or "是" or "1" ||
            value.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Disabled") || value is "停用" or "否" or "0" ||
            value.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        errors.Add(SharedResourceText.Get("ExcelImport.Row.InvalidEnabledValue", row.RowNumber));
        return true;
    }

    private sealed record UserImportPlan(
        int RowNumber,
        ApplicationUser? Existing,
        string UserName,
        string DisplayName,
        string? Password,
        string? StaffNumber,
        Guid? CollegeId,
        string[] Roles,
        bool IsEnabled,
        Teacher? Teacher,
        Student? Student);
}

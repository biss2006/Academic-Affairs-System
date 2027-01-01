using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed record PersonnelImportResult(ExcelImportResult? Result = null, IReadOnlyList<string>? Errors = null);

internal sealed partial class PersonnelImportCommands(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, IAppCache cache)
{
    internal async Task<PersonnelImportResult> ImportAsync(
        string kind, IReadOnlyList<ExcelRow> rows, bool validateOnly, CancellationToken cancellationToken)
    {
        var outcome = await db.ExecuteInRetriableTransactionAsync<PersonnelImportResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var errors = new List<string>();
                try
                {
                    var result = kind.Equals(
                        "teachers",
                        StringComparison.OrdinalIgnoreCase)
                        ? await ImportTeachersAsync(rows, errors, cancellationToken)
                        : await ImportStudentsAsync(rows, errors, cancellationToken);
                    if (errors.Count > 0) return new PersonnelImportResult(Errors: errors);
                    await db.SaveChangesAsync(cancellationToken);
                    if (validateOnly) return new PersonnelImportResult(result with { Preview = true });
                    await transaction.CommitAsync(cancellationToken);
                    return new PersonnelImportResult(result);
                }
                catch (DbUpdateException)
                {
                    return new PersonnelImportResult();
                }
                finally
                {
                    db.ChangeTracker.Clear();
                }
            }, cancellationToken);

        if (outcome.Result is { Preview: false })
        {
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, cancellationToken);
            await cache.RemoveByTagAsync(AppCacheTags.Analytics, cancellationToken);
        }
        return outcome;
    }

    private bool CanAccessCollege(Guid collegeId) =>
        currentUserDataScope.Current.CanAccessCollege(collegeId);

    private static Gender? ParseGender(ExcelRow row, List<string> errors)
    {
        var value = row["性别"];
        if (string.IsNullOrWhiteSpace(value) || value is "未设置" or "未知" || SharedResourceText.MatchesTranslation(value, "Exports.Values.GenderNotSet") ||
            value.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return Gender.Unknown;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Male") || value.Equals("Male", StringComparison.OrdinalIgnoreCase))
            return Gender.Male;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Female") || value.Equals("Female", StringComparison.OrdinalIgnoreCase))
            return Gender.Female;
        errors.Add(SharedResourceText.Get("Personnel.Import.InvalidGender", row.RowNumber));
        return null;
    }

    private static TeacherStatus? ParseTeacherStatus(ExcelRow row, List<string> errors)
    {
        var value = row["任职状态"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Employment.Active") || value.Equals("Active", StringComparison.OrdinalIgnoreCase))
            return TeacherStatus.Active;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Employment.OnLeave") || value.Equals("OnLeave", StringComparison.OrdinalIgnoreCase))
            return TeacherStatus.OnLeave;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Employment.Retired") || value.Equals("Retired", StringComparison.OrdinalIgnoreCase))
            return TeacherStatus.Retired;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Employment.Departed") || value.Equals("Departed", StringComparison.OrdinalIgnoreCase))
            return TeacherStatus.Departed;
        errors.Add(SharedResourceText.Get("Personnel.Import.InvalidEmploymentStatus", row.RowNumber));
        return null;
    }

    private static StudentStatus? ParseStudentStatus(ExcelRow row, List<string> errors)
    {
        var value = row["学籍状态"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Enrollment.Active") || value.Equals("Active", StringComparison.OrdinalIgnoreCase))
            return StudentStatus.Active;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Enrollment.Suspended") || value.Equals("Suspended", StringComparison.OrdinalIgnoreCase))
            return StudentStatus.Suspended;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Enrollment.Retained") || value.Equals("Retained", StringComparison.OrdinalIgnoreCase))
            return StudentStatus.Retained;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Enrollment.Graduated") || value.Equals("Graduated", StringComparison.OrdinalIgnoreCase))
            return StudentStatus.Graduated;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Enrollment.Withdrawn") || value.Equals("Withdrawn", StringComparison.OrdinalIgnoreCase))
            return StudentStatus.Withdrawn;
        errors.Add(SharedResourceText.Get("Personnel.Import.InvalidStudentStatus", row.RowNumber));
        return null;
    }

    private static bool? ParseTeacherType(ExcelRow row, List<string> errors)
    {
        var value = row["教师类别"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.TeacherType.Internal") || value == "否" || value == "0") return false;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.TeacherType.External") || value == "是" || value == "1") return true;
        errors.Add(SharedResourceText.Get("Personnel.Import.InvalidTeacherType", row.RowNumber));
        return null;
    }
}

namespace Jiaowu.Api.Modules.CampusServices.Application;

internal enum CampusStatus { Success, Saved, Missing, Forbidden, Invalid, Conflict }

internal sealed record CampusResult(CampusStatus Status, object? Value = null)
{
    public static CampusResult Found(object value) => new(CampusStatus.Success, value);
    public static CampusResult Saved() => new(CampusStatus.Saved);
    public static CampusResult Missing() => new(CampusStatus.Missing);
    public static CampusResult Forbidden() => new(CampusStatus.Forbidden);
    public static CampusResult Invalid(object? value = null) => new(CampusStatus.Invalid, value);
    public static CampusResult Conflict(object value) => new(CampusStatus.Conflict, value);
}

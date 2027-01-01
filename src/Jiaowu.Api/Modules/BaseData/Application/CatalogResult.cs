namespace Jiaowu.Api.Modules.BaseData.Application;

internal enum CatalogStatus { Found, Created, Saved, Missing, Forbidden, Invalid, Duplicate, Conflict, Referenced }

internal sealed record CatalogResult(CatalogStatus Status, object? Value = null, string? Detail = null)
{
    internal static CatalogResult Found(object value) => new(CatalogStatus.Found, value);
    internal static CatalogResult Invalid(string detail) => new(CatalogStatus.Invalid, Detail: detail);
    internal static CatalogResult Conflict(string detail) => new(CatalogStatus.Conflict, Detail: detail);
    internal static CatalogResult Missing() => new(CatalogStatus.Missing);
}

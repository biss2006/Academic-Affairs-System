namespace Jiaowu.Api.Contracts;

/// <summary>
/// A forward-only keyset page.  <see cref="NextCursor"/> is opaque to clients and
/// must be sent back unchanged as the <c>cursor</c> query parameter.
/// </summary>
public sealed record CursorPagedResult<T>(
    IReadOnlyCollection<T> Items,
    string? NextCursor,
    bool HasMore,
    int PageSize,
    int? Total = null);

/// <summary>
/// Legacy offset-page response. New list endpoints must use
/// <see cref="CursorPagedResult{T}"/> instead.
/// </summary>
public sealed record PagedResult<T>(
    IReadOnlyCollection<T> Items,
    int Total,
    int Page,
    int PageSize);

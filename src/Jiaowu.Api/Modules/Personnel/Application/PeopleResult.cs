using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Modules.Personnel.Application;

internal enum PeopleStatus { Found, Saved, Created, Missing, Forbidden, Invalid, Conflict, Bad, MessageConflict, IdentityError }

internal sealed record PeopleResult(PeopleStatus Status, object? Value = null, string? Detail = null)
{
    public static PeopleResult Found(object value) => new(PeopleStatus.Found, value);
    public static PeopleResult Saved() => new(PeopleStatus.Saved);
    public static PeopleResult Created(Guid id) => new(PeopleStatus.Created, id);
    public static PeopleResult Missing() => new(PeopleStatus.Missing);
    public static PeopleResult Forbidden() => new(PeopleStatus.Forbidden);
    public static PeopleResult Invalid(string detail) => new(PeopleStatus.Invalid, Detail: detail);
    public static PeopleResult Conflict(string detail) => new(PeopleStatus.Conflict, Detail: detail);
    public static PeopleResult Identity(IdentityResult errors) => new(PeopleStatus.IdentityError, errors);
    public static PeopleResult Bad(object value) => new(PeopleStatus.Bad, value);
    public static PeopleResult MessageConflict(object value) => new(PeopleStatus.MessageConflict, value);
}

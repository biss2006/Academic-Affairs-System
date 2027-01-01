using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Identity.Contracts;

public sealed record NavigationPreferenceUpdateRequest(
    [Required] IReadOnlyList<string> FavoriteItemIds);

public sealed record NavigationPreferenceResponse(
    int SchemaVersion,
    bool IsCustomized,
    IReadOnlyList<string> FavoriteItemIds)
{
    public static NavigationPreferenceResponse Default { get; } = new(1, false, []);
}

internal sealed record NavigationPreferenceConfiguration(
    IReadOnlyList<string> FavoriteItemIds);

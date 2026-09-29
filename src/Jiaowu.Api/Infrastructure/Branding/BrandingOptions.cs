namespace Jiaowu.Api.Infrastructure.Branding;

public sealed class BrandingOptions
{
    public const string SectionName = "Branding";

    public string BrandName { get; set; } = string.Empty;
    public string InstitutionName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string ShortName { get; set; } = string.Empty;
    public string Tagline { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(BrandName) &&
        !string.IsNullOrWhiteSpace(InstitutionName) &&
        !string.IsNullOrWhiteSpace(ProductName) &&
        !string.IsNullOrWhiteSpace(ShortName) &&
        !string.IsNullOrWhiteSpace(Tagline) &&
        !string.IsNullOrWhiteSpace(Description);
}

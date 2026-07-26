namespace Jiaowu.Api.Infrastructure.OfficialDocuments;

public sealed class OfficialDocumentOptions
{
    public const string SectionName = "OfficialDocuments";

    public string InstitutionName { get; set; } = "明序大学";
    public string IssuingOffice { get; set; } = "教务处";
    public string DocumentNumberPrefix { get; set; } = "MXU";
    public string? PublicBaseUrl { get; set; }
    public string? FontPath { get; set; }
}

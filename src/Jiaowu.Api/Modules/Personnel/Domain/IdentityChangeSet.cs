using Jiaowu.Api.Domain.Academic;
using System.Text.Json;

namespace Jiaowu.Api.Modules.Personnel.Domain;

public sealed record IdentityValueChange(string Field, string? OldValue, string? NewValue);
public sealed record IdentitySnapshot(Gender Gender, DateOnly? DateOfBirth, string? IdCardNumber,
    string? Nationality, string? Ethnicity, string? PoliticalStatus, string? NativePlace, string? SpecialTags, string? SpecialNeeds)
{
    public static IdentitySnapshot FromStudent(Student s) => new(s.Gender, s.DateOfBirth, s.IdCardNumber,
        s.Nationality, s.Ethnicity, s.PoliticalStatus, s.NativePlace, s.SpecialTags, s.SpecialNeeds);
}
public static class IdentityChangeSet
{
    internal static List<IdentityValueChange> Parse(string json) =>
        JsonSerializer.Deserialize<List<IdentityValueChange>>(json) ?? [];

    public static List<IdentityValueChange> Create(IdentitySnapshot before, IdentitySnapshot after)
    {
        var result = new List<IdentityValueChange>();
        void Add(string field, string? oldValue, string? newValue)
        { if (oldValue != newValue) result.Add(new(field, oldValue, newValue)); }
        Add("Gender", before.Gender.ToString(), after.Gender.ToString());
        Add("DateOfBirth", before.DateOfBirth?.ToString("yyyy-MM-dd"), after.DateOfBirth?.ToString("yyyy-MM-dd"));
        Add("IdCardNumber", before.IdCardNumber, after.IdCardNumber);
        Add("Nationality", before.Nationality, after.Nationality);
        Add("Ethnicity", before.Ethnicity, after.Ethnicity);
        Add("PoliticalStatus", before.PoliticalStatus, after.PoliticalStatus);
        Add("NativePlace", before.NativePlace, after.NativePlace);
        Add("SpecialTags", before.SpecialTags, after.SpecialTags);
        Add("SpecialNeeds", before.SpecialNeeds, after.SpecialNeeds);
        return result;
    }
}

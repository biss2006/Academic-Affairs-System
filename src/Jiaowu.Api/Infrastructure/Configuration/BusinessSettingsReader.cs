using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Configuration;

public sealed class BusinessSettingsReader(AppDbContext db, IConfiguration configuration)
{
    public static readonly Guid SettingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private BusinessSetting? cached;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (await db.BusinessSettings.AsNoTracking().AnyAsync(x => x.Id == SettingId, ct)) return;
        var item = Defaults();
        db.BusinessSettings.Add(item);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.Entry(item).State = EntityState.Detached;
            if (!await db.BusinessSettings.AsNoTracking().AnyAsync(x => x.Id == SettingId, ct)) throw;
        }
    }

    public BusinessSetting Read() => cached ??= db.BusinessSettings.AsNoTracking().SingleOrDefault(x => x.Id == SettingId) ?? Defaults();

    public BusinessSetting Defaults()
    {
        var brand = configuration.GetSection(BrandingOptions.SectionName).Get<BrandingOptions>() ?? new();
        var document = configuration.GetSection(OfficialDocumentOptions.SectionName).Get<OfficialDocumentOptions>() ?? new();
        var appeal = configuration.GetSection(GradeAppealOptions.SectionName).Get<GradeAppealOptions>() ?? new();
        return new BusinessSetting { Id = SettingId, BrandName = brand.BrandName, InstitutionName = brand.InstitutionName,
            ProductName = brand.ProductName, ShortName = brand.ShortName, Tagline = brand.Tagline, Description = brand.Description,
            IssuingOffice = document.IssuingOffice, DocumentNumberPrefix = document.DocumentNumberPrefix, GradeAppealWindowDays = appeal.WindowDays };
    }

    public BrandingOptions Brand() { var s = Read(); return new() { BrandName = s.BrandName, InstitutionName = s.InstitutionName, ProductName = s.ProductName, ShortName = s.ShortName, Tagline = s.Tagline, Description = s.Description }; }
    public OfficialDocumentOptions Document() { var s = Read(); var o = configuration.GetSection(OfficialDocumentOptions.SectionName).Get<OfficialDocumentOptions>() ?? new(); o.InstitutionName = s.InstitutionName; o.IssuingOffice = s.IssuingOffice; o.DocumentNumberPrefix = s.DocumentNumberPrefix; return o; }
}

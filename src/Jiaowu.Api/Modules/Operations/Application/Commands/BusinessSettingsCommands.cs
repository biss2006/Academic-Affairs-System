using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Configuration;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Operations.Contracts;

namespace Jiaowu.Api.Modules.Operations.Application.Commands;

internal sealed class BusinessSettingsCommands(AppDbContext db, BusinessSettingsReader reader)
{
    public async Task SaveTimelinessAsync(bool enabled, CancellationToken ct)
    {
        var setting = await db.SystemFeatureSettings.SingleOrDefaultAsync(x => x.Key == "ApprovalTimeliness", ct);
        if (setting is null) { setting = new SystemFeatureSetting { Key = "ApprovalTimeliness" }; db.SystemFeatureSettings.Add(setting); }
        setting.IsEnabled = enabled;
        setting.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<string?> SaveAsync(BusinessSettingsRequest request, CancellationToken ct)
    {
        var fields = new[] { request.BrandName, request.InstitutionName, request.ProductName, request.ShortName, request.Tagline, request.Description, request.IssuingOffice, request.DocumentNumberPrefix };
        if (fields.Any(string.IsNullOrWhiteSpace)) return SharedResourceText.Get("BusinessSettings.Messages.AllSettingsRequired");
        var item = await db.BusinessSettings.SingleOrDefaultAsync(x => x.Id == BusinessSettingsReader.SettingId, ct);
        if (item is null) { item = reader.Defaults(); db.BusinessSettings.Add(item); }
        item.BrandName = request.BrandName.Trim(); item.InstitutionName = request.InstitutionName.Trim(); item.ProductName = request.ProductName.Trim();
        item.ShortName = request.ShortName.Trim(); item.Tagline = request.Tagline.Trim(); item.Description = request.Description.Trim();
        item.IssuingOffice = request.IssuingOffice.Trim(); item.DocumentNumberPrefix = request.DocumentNumberPrefix.Trim(); item.GradeAppealWindowDays = request.GradeAppealWindowDays;
        await db.SaveChangesAsync(ct);
        return null;
    }
}

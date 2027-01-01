using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Operations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Operations.Application.Commands;

internal sealed class SwaggerSettingsCommand(AppDbContext db)
{
    public async Task<SwaggerDocumentationSettings> UpdateAsync(
        UpdateSwaggerDocumentationSettings request,
        CancellationToken cancellationToken)
    {
        var setting = await db.SystemFeatureSettings.SingleOrDefaultAsync(
            x => x.Key == SystemFeatureKeys.SwaggerDocumentation,
            cancellationToken);
        if (setting is null)
        {
            setting = new SystemFeatureSetting
            {
                Key = SystemFeatureKeys.SwaggerDocumentation,
                IsEnabled = request.IsEnabled
            };
            db.SystemFeatureSettings.Add(setting);
        }
        else
        {
            setting.IsEnabled = request.IsEnabled;
            setting.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new SwaggerDocumentationSettings(setting.IsEnabled);
    }
}

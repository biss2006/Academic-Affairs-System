using Jiaowu.Api.Infrastructure.Plugins;

namespace Jiaowu.Api.Infrastructure.Middleware;

public sealed class PluginAvailabilityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        BuiltInPluginCatalog catalog,
        PluginRuntimeService runtime)
    {
        var plugin = catalog.FindByApiPath(context.Request.Path);
        var externalPluginId = GetExternalPluginId(context.Request.Path);
        var pluginId = plugin?.Id ?? externalPluginId;
        if (pluginId is not null &&
            !await runtime.IsEnabledAsync(pluginId, context.RequestAborted))
        {
            await Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "功能暂未开放",
                detail: plugin is null
                    ? "该扩展插件当前不可用。"
                    : $"“{plugin.Name}”插件当前已停用。")
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static string? GetExternalPluginId(PathString path)
    {
        const string prefix = "/api/plugin-extensions/";
        var value = path.Value;
        if (value is null || !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;
        var remainder = value[prefix.Length..];
        var slash = remainder.IndexOf('/');
        var pluginId = slash < 0 ? remainder : remainder[..slash];
        return string.IsNullOrWhiteSpace(pluginId) ? null : pluginId;
    }
}

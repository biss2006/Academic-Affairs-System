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
        if (plugin is not null &&
            !await runtime.IsEnabledAsync(plugin.Id, context.RequestAborted))
        {
            await Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "功能暂未开放",
                detail: $"“{plugin.Name}”插件当前已停用。")
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }
}

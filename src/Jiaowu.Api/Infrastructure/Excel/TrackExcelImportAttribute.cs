using System.Security.Cryptography;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jiaowu.Api.Infrastructure.Excel;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TrackExcelImportAttribute(
    string module,
    string target,
    string? targetRouteKey = null) : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        var file = context.ActionArguments.Values.OfType<IFormFile>().FirstOrDefault();
        var executed = await next();
        if (file is null) return;

        var services = context.HttpContext.RequestServices;
        var logger = services.GetRequiredService<ILogger<TrackExcelImportAttribute>>();
        try
        {
            var current = services.GetRequiredService<ICurrentUserDataScope>().Current;
            var errors = ImportBatchResultParser.Errors(executed.Result);
            var importResult = ImportBatchResultParser.Success(executed.Result);
            var resolvedTarget = targetRouteKey is null
                ? target
                : context.RouteData.Values.TryGetValue(targetRouteKey, out var routeValue)
                    ? $"{target}:{routeValue}"
                    : target;
            var batch = new DataImportBatch
            {
                Module = module,
                Target = resolvedTarget,
                FileName = Path.GetFileName(file.FileName)[..Math.Min(
                    Path.GetFileName(file.FileName).Length, 255)],
                FileSize = file.Length,
                FileSha256 = await HashAsync(file, CancellationToken.None),
                CreatedByUserId = current.UserId,
                CollegeId = current.CollegeId,
                Status = importResult is not null
                    ? importResult.Preview
                        ? DataImportBatchStatus.PreviewSucceeded
                        : DataImportBatchStatus.Succeeded
                    : DataImportBatchStatus.Failed,
                TotalRows = importResult?.Total ?? 0,
                CreatedCount = importResult?.Created ?? 0,
                UpdatedCount = importResult?.Updated ?? 0,
                ErrorCount = errors.Count,
                ErrorJson = errors.Count == 0 ? null : JsonSerializer.Serialize(errors),
                CompletedAt = DateTime.UtcNow
            };
            await using var scope = services.GetRequiredService<IServiceScopeFactory>()
                .CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.DataImportBatches.Add(batch);
            await db.SaveChangesAsync(CancellationToken.None);
            context.HttpContext.Response.Headers["X-Import-Batch-Id"] = batch.Id.ToString();
            if (executed.Result is ObjectResult
                {
                    Value: ExcelImportResult
                } objectResult && importResult is not null)
                objectResult.Value = importResult with { BatchId = batch.Id };
        }
        catch (Exception exception)
        {
            logger.LogError(exception,
                "Failed to persist import audit for module {Module}.", module);
        }
    }

    private static async Task<string> HashAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

internal static class ImportBatchResultParser
{
    public static ExcelImportResult? Success(IActionResult? result)
    {
        if (result is not ObjectResult
            {
                StatusCode: null or >= 200 and < 300,
                Value: not null
            } success) return null;
        if (success.Value is ExcelImportResult value) return value;
        var element = JsonSerializer.SerializeToElement(success.Value);
        var created = Integer(element, "created");
        var updated = Integer(element, "updated");
        if (updated == 0)
            updated = Integer(element, "imported", "adjusted", "assigned");
        var total = Integer(element, "total");
        if (total == 0)
            total = Integer(element, "count", "imported", "adjusted", "assigned");
        if (total == 0) total = updated > 0 ? updated : created;
        return new ExcelImportResult(created, updated, total);
    }

    public static IReadOnlyList<string> Errors(IActionResult? result)
    {
        if (result is ObjectResult { Value: ValidationProblemDetails validation })
            return validation.Errors.Values.SelectMany(x => x)
                .Where(x => !string.IsNullOrWhiteSpace(x)).Take(200).ToArray();
        if (result is ObjectResult { Value: ProblemDetails problem })
            return [problem.Detail ?? problem.Title ?? "导入失败。"];
        return result switch
        {
            BadRequestObjectResult badRequest => [badRequest.Value?.ToString() ?? "导入失败。"],
            ConflictObjectResult conflict => [conflict.Value?.ToString() ?? "导入冲突。"],
            ObjectResult { StatusCode: >= 400 } failure =>
                [failure.Value?.ToString() ?? "导入失败。"],
            StatusCodeResult { StatusCode: >= 400 } failure =>
                [$"导入请求失败（HTTP {failure.StatusCode}）。"],
            _ => []
        };
    }

    private static int Integer(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) return 0;
        foreach (var property in element.EnumerateObject())
            if (names.Any(name => property.Name.Equals(
                    name, StringComparison.OrdinalIgnoreCase)) &&
                property.Value.TryGetInt32(out var result))
                return result;
        return 0;
    }
}

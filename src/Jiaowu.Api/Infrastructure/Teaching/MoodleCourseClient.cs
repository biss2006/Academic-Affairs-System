using System.Text.Json;

namespace Jiaowu.Api.Infrastructure.Teaching;

public sealed class MoodleCourseClient(IHttpClientFactory clients, IConfiguration configuration)
{
    public bool IsConfigured => TryGetSettings(out _, out _, out _);

    private bool TryGetSettings(out Uri baseUri, out string token, out int categoryId)
    {
        var address = configuration["Moodle:BaseUrl"]?.Trim().TrimEnd('/') + "/";
        token = configuration["Moodle:Token"]?.Trim() ?? "";
        var validCategory = int.TryParse(configuration["Moodle:CategoryId"], out categoryId) && categoryId > 0;
        var validUri = Uri.TryCreate(address, UriKind.Absolute, out var parsed) &&
            parsed.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(parsed.UserInfo) &&
            string.IsNullOrEmpty(parsed.Query) && string.IsNullOrEmpty(parsed.Fragment);
        baseUri = validUri ? parsed! : null!;
        return validUri && token.Length > 0 && validCategory;
    }

    public async Task<string> CreateOrRecoverAsync(Guid taskId, string name, CancellationToken ct)
    {
        if (!TryGetSettings(out var baseUri, out var token, out var categoryId))
            throw new MoodleIntegrationException("Moodle 未配置或配置无效。");
        var key = "jiaowu-" + taskId.ToString("N");
        var found = await FindAsync(baseUri, token, key, ct);
        if (found is null)
        {
            using var created = await CallAsync(baseUri, token, "core_course_create_courses", new()
            {
                ["courses[0][fullname]"] = name,
                ["courses[0][shortname]"] = key,
                ["courses[0][idnumber]"] = key,
                ["courses[0][categoryid]"] = categoryId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["courses[0][visible]"] = "0"
            }, ct);
            if (created.RootElement.ValueKind != JsonValueKind.Array || created.RootElement.GetArrayLength() != 1 ||
                !created.RootElement[0].TryGetProperty("id", out var idValue) || !idValue.TryGetInt64(out var newId) || newId <= 0)
                throw new MoodleIntegrationException("Moodle 返回的课程信息无效；请重试以恢复关联。");
            found = newId;
        }
        return new Uri(baseUri, "course/view.php?id=" + found.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToString();
    }

    private async Task<long?> FindAsync(Uri baseUri, string token, string key, CancellationToken ct)
    {
        using var result = await CallAsync(baseUri, token, "core_course_get_courses_by_field", new()
        {
            ["field"] = "shortname", ["value"] = key
        }, ct);
        if (result.RootElement.ValueKind != JsonValueKind.Object ||
            !result.RootElement.TryGetProperty("courses", out var courses) || courses.ValueKind != JsonValueKind.Array)
            throw new MoodleIntegrationException("Moodle 返回的查询结果无效。");
        if (courses.GetArrayLength() == 0) return null;
        if (courses.GetArrayLength() != 1 || courses[0].ValueKind != JsonValueKind.Object ||
            !courses[0].TryGetProperty("idnumber", out var idnumber) || idnumber.ValueKind != JsonValueKind.String ||
            idnumber.GetString() != key || !courses[0].TryGetProperty("id", out var id) || !id.TryGetInt64(out var value) || value <= 0)
            throw new MoodleIntegrationException("Moodle 中存在标识冲突，请管理员检查后再试。");
        return value;
    }

    private async Task<JsonDocument> CallAsync(Uri baseUri, string token, string function, Dictionary<string, string> parameters, CancellationToken ct)
    {
        parameters["wstoken"] = token;
        parameters["wsfunction"] = function;
        parameters["moodlewsrestformat"] = "json";
        try
        {
            using var content = new FormUrlEncodedContent(parameters);
            using var response = await clients.CreateClient("Moodle").PostAsync(new Uri(baseUri, "webservice/rest/server.php"), content, ct);
            response.EnsureSuccessStatusCode();
            var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("exception", out _))
            {
                json.Dispose();
                throw new MoodleIntegrationException("Moodle 拒绝了请求，请检查服务权限和课程分类。");
            }
            return json;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new MoodleIntegrationException("无法确认 Moodle 操作结果，请检查连接后重试。", ex);
        }
    }
}

public sealed class MoodleIntegrationException(string message, Exception? inner = null) : Exception(message, inner);

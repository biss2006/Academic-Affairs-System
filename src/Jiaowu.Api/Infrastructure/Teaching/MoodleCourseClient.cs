using System.Text.Json;

namespace Jiaowu.Api.Infrastructure.Teaching;

public sealed class MoodleCourseClient(IHttpClientFactory clients, IConfiguration configuration)
{
    public bool IsConfigured => TryGetSettings(out _, out _, out _);
    public bool CanSyncTeachers => IsConfigured && int.TryParse(configuration["Moodle:TeacherRoleId"], out var role) && role > 0;
    public bool CanSyncStudents => IsConfigured && int.TryParse(configuration["Moodle:StudentRoleId"], out var role) && role > 0;

    public bool IsCourseIdLink(string url, long courseId)
    {
        if (courseId <= 0 || !TryGetSettings(out var baseUri, out _, out _) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.GetLeftPart(UriPartial.Path), new Uri(baseUri, "course/view.php").GetLeftPart(UriPartial.Path), StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo)) return false;
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
        return !query.ContainsKey("name") && !query.ContainsKey("idnumber") && query.TryGetValue("id", out var id) && long.TryParse(id.ToString(), out var parsed) && parsed == courseId;
    }

    public Task SyncTeachersAsync(string courseUrl, IReadOnlyList<string> teacherNumbers, CancellationToken ct) =>
        EnrolUsersAsync(courseUrl, teacherNumbers, "TeacherRoleId", ct);

    public Task SyncStudentsAsync(string courseUrl, IReadOnlyList<string> studentNumbers, CancellationToken ct) =>
        EnrolUsersAsync(courseUrl, studentNumbers, "StudentRoleId", ct);

    private async Task EnrolUsersAsync(string courseUrl, IReadOnlyList<string> teacherNumbers, string roleSetting, CancellationToken ct)
    {
        if (!TryGetSettings(out var baseUri, out var token, out _) ||
            !int.TryParse(configuration[$"Moodle:{roleSetting}"], out var roleId) || roleId <= 0)
            throw new MoodleIntegrationException("请配置 Moodle 对应角色 ID 和服务连接。");
        if (!Uri.TryCreate(courseUrl, UriKind.Absolute, out var courseUri) ||
            !string.Equals(courseUri.GetLeftPart(UriPartial.Path), new Uri(baseUri, "course/view.php").GetLeftPart(UriPartial.Path), StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(courseUri.UserInfo))
            throw new MoodleIntegrationException("课程链接与配置的 Moodle 站点不匹配，无法同步教师。");
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(courseUri.Query);
        long courseId;
        if (query.TryGetValue("name", out var shortname) && !string.IsNullOrWhiteSpace(shortname.ToString()))
            courseId = await LookupCourseIdAsync(baseUri, token, "shortname", shortname.ToString(), ct) ?? throw new MoodleIntegrationException("未找到 Moodle 课程简称对应的课程。");
        else if (query.TryGetValue("idnumber", out var number) && !string.IsNullOrWhiteSpace(number.ToString()))
            courseId = await LookupCourseIdAsync(baseUri, token, "idnumber", number.ToString(), ct) ?? throw new MoodleIntegrationException("未找到 Moodle 课程编号对应的课程。");
        else if (!query.TryGetValue("id", out var idText) || !long.TryParse(idText.ToString(), out courseId) || courseId <= 0)
            throw new MoodleIntegrationException("Moodle 课程链接缺少有效的课程标识。");
        if (teacherNumbers.Count == 0) throw new MoodleIntegrationException("教学任务名单为空。");
        var usernames = teacherNumbers.Select(number => number.ToLowerInvariant()).ToArray();
        if (usernames.Distinct(StringComparer.Ordinal).Count() != usernames.Length)
            throw new MoodleIntegrationException("人员编号转换为小写后出现重复，无法安全匹配 Moodle 账号。");
        var usersQuery = new Dictionary<string, string> { ["field"] = "username" };
        for (var i = 0; i < usernames.Length; i++) usersQuery[$"values[{i}]"] = usernames[i];
        using var response = await CallAsync(baseUri, token, "core_user_get_users_by_field", usersQuery, ct);
        if (response.RootElement.ValueKind != JsonValueKind.Array) throw new MoodleIntegrationException("Moodle 用户查询结果无效。");
        var users = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var user in response.RootElement.EnumerateArray())
        {
            if (!user.TryGetProperty("username", out var username) || username.ValueKind != JsonValueKind.String ||
                !user.TryGetProperty("id", out var id) || !id.TryGetInt64(out var userId) || userId <= 0 ||
                (user.TryGetProperty("suspended", out var suspended) && (suspended.ValueKind == JsonValueKind.True || suspended.ValueKind == JsonValueKind.Number && suspended.GetInt32() != 0)) ||
                !users.TryAdd(username.GetString()!, userId))
                throw new MoodleIntegrationException("Moodle 用户信息无效或存在重复、停用账号。");
        }
        if (usernames.Any(number => !users.ContainsKey(number)))
            throw new MoodleIntegrationException("部分人员编号未匹配到 Moodle 用户名，请检查账号后重试。");
        var enrollments = new Dictionary<string, string>();
        for (var i = 0; i < usernames.Length; i++)
        {
            enrollments[$"enrolments[{i}][roleid]"] = roleId.ToString();
            enrollments[$"enrolments[{i}][userid]"] = users[usernames[i]].ToString();
            enrollments[$"enrolments[{i}][courseid]"] = courseId.ToString();
        }
        using var enrolled = await CallAsync(baseUri, token, "enrol_manual_enrol_users", enrollments, ct);
    }

    private bool TryGetSettings(out Uri baseUri, out string token, out int categoryId)
    {
        var address = configuration["Moodle:BaseUrl"]?.Trim().TrimEnd('/') + "/";
        token = configuration["Moodle:Token"]?.Trim() ?? "";
        int.TryParse(configuration["Moodle:CategoryId"], out categoryId);
        var validUri = Uri.TryCreate(address, UriKind.Absolute, out var parsed) &&
            parsed.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(parsed.UserInfo) &&
            string.IsNullOrEmpty(parsed.Query) && string.IsNullOrEmpty(parsed.Fragment);
        baseUri = validUri ? parsed! : null!;
        return validUri && token.Length > 0;
    }

    public async Task<string> CreateOrRecoverAsync(Guid taskId, string taskNumber, string name, CancellationToken ct, int? mappedCategoryId = null)
    {
        if (!TryGetSettings(out var baseUri, out var token, out var categoryId))
            throw new MoodleIntegrationException("Moodle 未配置或配置无效。");
        var key = "jiaowu-" + taskId.ToString("N");
        await EnsureNoCopyAsync(baseUri, token, taskId, ct);
        var legacy = await FindAsync(baseUri, token, key, ct, taskNumber);
        var matching = await LookupCourseIdAsync(baseUri, token, "idnumber", taskNumber, ct);
        if (legacy is not null && matching is not null && legacy != matching)
            throw new MoodleIntegrationException("旧课程标识与教学班编号指向不同课程，请检查后手动关联。");
        var found = legacy ?? matching;
        if (found is null)
        {
            categoryId = mappedCategoryId ?? categoryId;
            if (categoryId <= 0) throw new MoodleIntegrationException("请先配置该学院和学期的 Moodle 分类。");
            using var created = await CallAsync(baseUri, token, "core_course_create_courses", new()
            {
                ["courses[0][fullname]"] = name,
                ["courses[0][shortname]"] = key,
                ["courses[0][idnumber]"] = taskNumber,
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

    public async Task<string> CopyCourseAsync(Guid taskId, string taskNumber, string name, long templateId, CancellationToken ct, int? mappedCategoryId = null)
    {
        if (!TryGetSettings(out var baseUri, out var token, out var categoryId)) throw new MoodleIntegrationException("Moodle 未配置或配置无效。");
        categoryId = mappedCategoryId ?? categoryId;
        if (categoryId <= 0) throw new MoodleIntegrationException("请先配置该学院和学期的 Moodle 分类。");
        if (templateId <= 0) throw new MoodleIntegrationException("请输入有效的模板课程 ID。");
        var key = "jiaowu-" + taskId.ToString("N");
        await EnsureNoCopyAsync(baseUri, token, taskId, ct);
        if (await FindAsync(baseUri, token, key, ct, taskNumber) is not null || await LookupCourseIdAsync(baseUri, token, "idnumber", taskNumber, ct) is not null)
            throw new MoodleIntegrationException("Moodle 中已存在相同标识的课程，请检查后手动关联。");
        key = "jiaowu-copy-" + taskId.ToString("N");
        using var copied = await CallAsync(baseUri, token, "core_course_duplicate_course", new()
        {
            ["courseid"] = templateId.ToString(), ["fullname"] = name, ["shortname"] = key,
            ["categoryid"] = categoryId.ToString(), ["visible"] = "0",
            ["options[0][name]"] = "users", ["options[0][value]"] = "0",
            ["options[1][name]"] = "role_assignments", ["options[1][value]"] = "0"
        }, ct);
        if (copied.RootElement.ValueKind != JsonValueKind.Object || !copied.RootElement.TryGetProperty("id", out var id) || !id.TryGetInt64(out var courseId) || courseId <= 0)
            throw new MoodleIntegrationException("复制结果不确定，请在 Moodle 核对课程后手动关联。");
        using var updated = await CallAsync(baseUri, token, "core_course_update_courses", new()
        {
            ["courses[0][id]"] = courseId.ToString(), ["courses[0][idnumber]"] = taskNumber
        }, ct);
        return new Uri(baseUri, "course/view.php?id=" + courseId.ToString()).ToString();
    }

    private async Task EnsureNoCopyAsync(Uri baseUri, string token, Guid taskId, CancellationToken ct)
    {
        using var result = await CallAsync(baseUri, token, "core_course_get_courses_by_field", new()
        {
            ["field"] = "shortname", ["value"] = "jiaowu-copy-" + taskId.ToString("N")
        }, ct);
        if (result.RootElement.ValueKind != JsonValueKind.Object || !result.RootElement.TryGetProperty("courses", out var courses) || courses.ValueKind != JsonValueKind.Array)
            throw new MoodleIntegrationException("Moodle 返回的查询结果无效。");
        if (courses.GetArrayLength() > 0) throw new MoodleIntegrationException("Moodle 中已存在复制课程或未完成的复制，请检查后手动关联或处理。");
    }

    private async Task<long?> FindAsync(Uri baseUri, string token, string key, CancellationToken ct, string taskNumber)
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
            (idnumber.GetString() != key && idnumber.GetString() != taskNumber) || !courses[0].TryGetProperty("id", out var id) || !id.TryGetInt64(out var value) || value <= 0)
            throw new MoodleIntegrationException("Moodle 中存在标识冲突，请管理员检查后再试。");
        return value;
    }

    private async Task<long?> LookupCourseIdAsync(Uri baseUri, string token, string field, string value, CancellationToken ct)
    {
        using var result = await CallAsync(baseUri, token, "core_course_get_courses_by_field", new() { ["field"] = field, ["value"] = value }, ct);
        if (result.RootElement.ValueKind != JsonValueKind.Object || !result.RootElement.TryGetProperty("courses", out var courses) || courses.ValueKind != JsonValueKind.Array)
            throw new MoodleIntegrationException("Moodle 返回的查询结果无效。");
        if (courses.GetArrayLength() == 0) return null;
        if (courses.GetArrayLength() != 1 || courses[0].ValueKind != JsonValueKind.Object ||
            !courses[0].TryGetProperty(field, out var actual) || actual.ValueKind != JsonValueKind.String || actual.GetString() != value ||
            !courses[0].TryGetProperty("id", out var id) || !id.TryGetInt64(out var courseId) || courseId <= 0)
            throw new MoodleIntegrationException("Moodle 课程编号不唯一或返回的标识不匹配，请管理员检查。");
        return courseId;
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

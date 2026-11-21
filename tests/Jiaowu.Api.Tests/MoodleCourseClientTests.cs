using System.Net;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.Extensions.Configuration;

namespace Jiaowu.Api.Tests;

public sealed class MoodleCourseClientTests
{
    [Fact]
    public async Task StudentImport_ValidatesAllAccountsBeforeEnrollingWithStudentRole()
    {
        var handler = new TeacherHandler();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Moodle:BaseUrl"] = "https://moodle.example.edu/sub", ["Moodle:Token"] = "token", ["Moodle:CategoryId"] = "4", ["Moodle:StudentRoleId"] = "5"
        }).Build();
        var client = new MoodleCourseClient(new Factory(new HttpClient(handler)), config);
        await Assert.ThrowsAsync<MoodleIntegrationException>(() => client.SyncStudentsAsync("https://moodle.example.edu/sub/course/view.php?id=42", ["T01", "missing"], CancellationToken.None));
        Assert.Single(handler.Requests);
        await client.SyncStudentsAsync("https://moodle.example.edu/sub/course/view.php?id=42", ["T01"], CancellationToken.None);
        Assert.Contains("enrolments%5B0%5D%5Broleid%5D=5", handler.Requests.Last());
    }

    [Fact]
    public async Task CopyCourse_ExcludesUsersAndDoesNotReuseUnknownExistingCourse()
    {
        var handler = new CopyHandler();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Moodle:BaseUrl"] = "https://moodle.example.edu/sub", ["Moodle:Token"] = "token", ["Moodle:CategoryId"] = "4"
        }).Build();
        var client = new MoodleCourseClient(new Factory(new HttpClient(handler)), config);
        Assert.Equal("https://moodle.example.edu/sub/course/view.php?id=42", await client.CopyCourseAsync(Guid.NewGuid(), "课程", 5, CancellationToken.None));
        Assert.Contains("options%5B0%5D%5Bvalue%5D=0", handler.Requests[2]);
        handler.HasPartial = true;
        await Assert.ThrowsAsync<MoodleIntegrationException>(() => client.CopyCourseAsync(Guid.NewGuid(), "课程", 5, CancellationToken.None));
        Assert.Equal(4, handler.Requests.Count);
    }

    private sealed class CopyHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public bool HasPartial { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(body);
            var data = body.Contains("duplicate_course") ? "{\"id\":42}" : HasPartial ? "{\"courses\":[{\"id\":42,\"idnumber\":\"\"}]}" : "{\"courses\":[]}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(data) };
        }
    }

    [Fact]
    public async Task TeacherSync_RequiresAllUsersBeforeEnrolment()
    {
        var handler = new TeacherHandler();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Moodle:BaseUrl"] = "https://moodle.example.edu/sub", ["Moodle:Token"] = "token", ["Moodle:CategoryId"] = "4", ["Moodle:TeacherRoleId"] = "3"
        }).Build();
        var client = new MoodleCourseClient(new Factory(new HttpClient(handler)), config);
        await Assert.ThrowsAsync<MoodleIntegrationException>(() => client.SyncTeachersAsync("https://moodle.example.edu/sub/course/view.php?id=42", ["T01", "MISSING"], CancellationToken.None));
        Assert.Single(handler.Requests);
        await client.SyncTeachersAsync("https://moodle.example.edu/sub/course/view.php?id=42", ["T01"], CancellationToken.None);
        Assert.Contains("enrol_manual_enrol_users", handler.Requests.Last());
        await Assert.ThrowsAsync<MoodleIntegrationException>(() => client.SyncTeachersAsync("https://other.example.edu/sub/course/view.php?id=42", ["T01"], CancellationToken.None));
        Assert.Equal(3, handler.Requests.Count);
    }

    private sealed class TeacherHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(body);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body.Contains("core_user_get_users_by_field") ? "[{\"id\":7,\"username\":\"T01\",\"suspended\":0}]" : "null") };
        }
    }

    [Fact]
    public async Task CreatesHiddenCourseAndRecoversUsingStableIdentifiers()
    {
        var taskId = Guid.NewGuid();
        var key = "jiaowu-" + taskId.ToString("N");
        var handler = new StubHandler();
        var client = Client(handler);
        var first = await client.CreateOrRecoverAsync(taskId, "测试课程", CancellationToken.None);
        Assert.Equal("https://moodle.example.edu/sub/course/view.php?id=42", first);
        Assert.Contains("courses%5B0%5D%5Bvisible%5D=0", handler.Requests[2]);
        Assert.Contains(key, handler.Requests[2]);
        handler.ExistingKey = key;
        var second = await client.CreateOrRecoverAsync(taskId, "测试课程", CancellationToken.None);
        Assert.Equal(first, second);
        Assert.Equal(5, handler.Requests.Count);
    }

    [Fact]
    public async Task RetryRecoversCourseAfterCreateResponseIsLost()
    {
        var taskId = Guid.NewGuid();
        var handler = new StubHandler { FailCreateOnce = true, RecoveryKey = "jiaowu-" + taskId.ToString("N") };
        var client = Client(handler);
        await Assert.ThrowsAsync<MoodleIntegrationException>(() => client.CreateOrRecoverAsync(taskId, "课程", CancellationToken.None));
        Assert.Equal("https://moodle.example.edu/sub/course/view.php?id=42", await client.CreateOrRecoverAsync(taskId, "课程", CancellationToken.None));
        Assert.Equal(5, handler.Requests.Count);
    }

    [Fact]
    public async Task RejectsExistingCourseWithUnexpectedIdNumber()
    {
        var handler = new StubHandler { ExistingKey = "different" };
        await Assert.ThrowsAsync<MoodleIntegrationException>(() => Client(handler).CreateOrRecoverAsync(Guid.NewGuid(), "课程", CancellationToken.None));
        Assert.Equal(2, handler.Requests.Count);
    }

    private static MoodleCourseClient Client(StubHandler handler)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Moodle:BaseUrl"] = "https://moodle.example.edu/sub", ["Moodle:Token"] = "test-token", ["Moodle:CategoryId"] = "4"
        }).Build();
        return new MoodleCourseClient(new Factory(new HttpClient(handler)), config);
    }

    private sealed class Factory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public string? ExistingKey { get; set; }
        public string? RecoveryKey { get; set; }
        public bool FailCreateOnce { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(body);
            if (FailCreateOnce && body.Contains("core_course_create_courses"))
            {
                FailCreateOnce = false;
                ExistingKey = RecoveryKey;
                throw new HttpRequestException("response lost");
            }
            var response = body.Contains("jiaowu-copy-") ? "{\"courses\":[]}" : body.Contains("core_course_create_courses") ? "[{\"id\":42,\"shortname\":\"x\"}]" :
                ExistingKey is null ? "{\"courses\":[]}" : $"{{\"courses\":[{{\"id\":42,\"idnumber\":\"{ExistingKey}\"}}]}}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
        }
    }
}

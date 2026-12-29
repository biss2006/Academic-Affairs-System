using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Jiaowu.Api.Modules.Notifications.Contracts;
using Jiaowu.Api.Modules.Notifications.Application;
using Jiaowu.Api.Modules.Notifications.Application.Commands;
using Jiaowu.Api.Modules.Notifications.Application.Queries;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    ILogger<NotificationsController>? logger = null,
    IOptions<NotificationDeliveryOptions>? deliveryOptions = null) : ControllerBase
{
    private const string Senders =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Counselor + "," +
        SystemRoles.Teacher;
    private readonly NotificationDeliveryOptions deliverySettings =
        deliveryOptions?.Value ?? new NotificationDeliveryOptions();

    [HttpGet]
    public async Task<ActionResult> GetNotifications(
        bool? unreadOnly,
        NotificationCategory? category,
        string? keyword,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Respond(await new MailboxQueries(db, currentUserDataScope.Current)
            .GetNotifications(unreadOnly, category, keyword, cursor, pageSize, cancellationToken));

    [HttpGet("unread-count")]
    public async Task<ActionResult> GetUnreadCount(CancellationToken cancellationToken) =>
        Respond(await new MailboxQueries(db, currentUserDataScope.Current)
            .GetUnreadCount(cancellationToken));

    [HttpGet("preferences")]
    public async Task<ActionResult> GetPreferences(CancellationToken cancellationToken) =>
        Respond(await new DeliveryQueries(db, currentUserDataScope.Current, deliverySettings)
            .GetPreferences(cancellationToken));

    [HttpPut("preferences")]
    public async Task<ActionResult> SavePreferences(
        SaveNotificationPreferenceRequest request,
        CancellationToken cancellationToken) =>
        Respond(await new PreferenceCommands(db, currentUserDataScope.Current)
            .SavePreferences(request, cancellationToken));

    [HttpPost("push-subscriptions")]
    public async Task<ActionResult> SavePushSubscription(
        SaveWebPushSubscriptionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await new PushCommands(db, currentUserDataScope.Current, deliverySettings)
            .SavePushSubscription(request, HttpContext?.Request.Headers.UserAgent.ToString() ?? string.Empty, cancellationToken));

    [HttpDelete("push-subscriptions/{id:guid}")]
    public async Task<ActionResult> DeletePushSubscription(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await new PushCommands(db, currentUserDataScope.Current, deliverySettings)
            .DeletePushSubscription(id, cancellationToken));

    [HttpGet("deliveries")]
    public async Task<ActionResult> GetDeliveries(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Respond(await new DeliveryQueries(db, currentUserDataScope.Current, deliverySettings)
            .GetDeliveries(page, pageSize, cancellationToken));

    [HttpGet("composer")]
    [Authorize(Roles = Senders)]
    public async Task<ActionResult> GetComposer(CancellationToken cancellationToken) =>
        Respond(await new ComposerQueries(db, currentUserDataScope.Current)
            .GetComposer(cancellationToken));

    [HttpGet("recipients")]
    [Authorize(Roles = Senders)]
    public async Task<ActionResult> GetRecipients(
        Guid? collegeId,
        string? role,
        Guid? administrativeClassId,
        Guid? teachingTaskId,
        string? keyword,
        string? cursor = null,
        int pageSize = 30,
        CancellationToken cancellationToken = default) =>
        Respond(await new RecipientQueries(db, currentUserDataScope.Current)
            .GetRecipients(collegeId, role, administrativeClassId, teachingTaskId, keyword, cursor, pageSize, cancellationToken));

    [HttpPost("send")]
    [Authorize(Roles = Senders)]
    public async Task<ActionResult> Send(
        SendMessageRequest request,
        CancellationToken cancellationToken) =>
        Respond(await new SendCommand(db, currentUserDataScope.Current, logger)
            .Send(request, cancellationToken));

    [HttpGet("sent")]
    [Authorize(Roles = Senders)]
    public async Task<ActionResult> GetSent(
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Respond(await new MailboxQueries(db, currentUserDataScope.Current)
            .GetSent(cursor, pageSize, cancellationToken));

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult> MarkRead(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await new ReadCommands(db, currentUserDataScope.Current)
            .MarkRead(id, cancellationToken));

    [HttpPost("read-all")]
    public async Task<ActionResult> MarkAllRead(
        CancellationToken cancellationToken) =>
        Respond(await new ReadCommands(db, currentUserDataScope.Current)
            .MarkAllRead(cancellationToken));

    private ActionResult Respond(NotificationResult result) => result switch
    {
        NotificationResult.Data data => Ok(data.Value),
        NotificationResult.Invalid invalid => ValidationProblem(invalid.Detail),
        NotificationResult.InvalidCursor cursor => BadRequest(cursor.Detail),
        NotificationResult.Blocked blocked => ConflictProblem(blocked.Detail),
        NotificationResult.Missing => NotFound(),
        NotificationResult.Denied => Forbid(),
        NotificationResult.Saved => NoContent(),
        NotificationResult.SendFailed => Problem(
            title: "消息未能发送",
            detail: "消息数据保存失败。请确认数据库已完成最新升级后重试；本次消息没有发送。",
            statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("Notifications.Messages.SendFailed"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private ActionResult ValidationProblem(string detail) =>
        BadRequest(new ProblemDetails
        {
            Title = SharedResourceText.Get("Notifications.Messages.MessageIncomplete"),
            Detail = detail,
            Status = StatusCodes.Status400BadRequest
        });
}

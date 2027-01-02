using Jiaowu.Api.Modules.Notifications.Contracts;
using System.Globalization;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Notifications;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Tests;

public sealed class NotificationsControllerTests
{
    [Fact]
    public async Task SelectedAudienceRejectsMixedScopeAndDeduplicatesBeforeDispatch()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(fixture.Db,
            new TestDataScope(fixture.Sender.Id, fixture.FirstCollege.Id, SystemRoles.CollegeAdmin));
        var recipient = fixture.CollegeRecipient.Id;
        var request = new SendMessageRequest("Title", "<p>Content</p>",
            RecipientMode: MessageRecipientMode.Selected,
            RecipientUserIds: [recipient, fixture.OutsideRecipient.Id]);
        Assert.IsType<BadRequestObjectResult>(await controller.Send(request, default));
        Assert.False(await fixture.Db.MessageDispatches.AnyAsync());
        Assert.False(await fixture.Db.Notifications.AnyAsync());

        Assert.IsType<OkObjectResult>(await controller.Send(
            request with { RecipientUserIds = [recipient, recipient] }, default));
        Assert.Equal(1, (await fixture.Db.MessageDispatches.SingleAsync()).RecipientCount);
        Assert.Equal(recipient, (await fixture.Db.Notifications.SingleAsync()).UserId);
    }

    [Fact]
    public async Task AnotherUserCannotReadOrDeleteMyPushSubscription()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var options = Options.Create(new NotificationDeliveryOptions
        {
            WebPush = new WebPushDeliveryOptions { Enabled = true }
        });
        NotificationsController For(Guid userId) => new(fixture.Db,
            new TestDataScope(userId, fixture.FirstCollege.Id), deliveryOptions: options)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var owner = For(fixture.Sender.Id);
        var other = For(fixture.CollegeRecipient.Id);
        var subscription = new SaveWebPushSubscriptionRequest(
            "https://fcm.googleapis.com/fcm/send/owner", new string('p', 32), new string('a', 16), null);
        Assert.IsType<OkObjectResult>(await owner.SavePushSubscription(subscription, default));
        var id = (await fixture.Db.WebPushSubscriptions.SingleAsync()).Id;
        var preferences = Assert.IsType<OkObjectResult>(await other.GetPreferences(default));
        Assert.Equal(0, JsonSerializer.SerializeToElement(preferences.Value).GetProperty("Subscriptions").GetArrayLength());
        Assert.IsType<NotFoundResult>(await other.DeletePushSubscription(id, default));
        Assert.IsType<NoContentResult>(await owner.DeletePushSubscription(id, default));
    }

    [Theory]
    [InlineData("<p>&nbsp;</p>")]
    [InlineData("<b></b>")]
    public async Task EmptyRichTextDoesNotCreateADispatch(string body)
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(fixture.Db,
            new TestDataScope(fixture.Sender.Id, null, SystemRoles.SuperAdmin));
        var result = await controller.Send(new SendMessageRequest("Title", body), default);
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.False(await fixture.Db.MessageDispatches.AnyAsync());
    }

    [Fact]
    public async Task Filtered_inbox_keeps_account_wide_unread_counts_across_pages_in_two_queries()
    {
        var commands = 0;
        await using var fixture = await NotificationFixture.CreateAsync(_ => commands++);
        var user = fixture.Sender.Id;
        var db = fixture.Db;
        db.Notifications.AddRange(
            new Notification { UserId = user, Title = "A", Content = "match", Category = NotificationCategory.Schedule },
            new Notification { UserId = user, Title = "B", Content = "match", Category = NotificationCategory.Schedule },
            new Notification { UserId = user, Title = "C", Content = "other" },
            new Notification { UserId = user, Title = "D", Content = "match", IsRead = true },
            new Notification { UserId = fixture.CollegeRecipient.Id, Title = "E", Content = "match", Category = NotificationCategory.Schedule });
        await db.SaveChangesAsync();
        var controller = new NotificationsController(db, new TestDataScope(user, fixture.FirstCollege.Id));

        async Task<JsonElement> ReadPage(string? cursor)
        {
            commands = 0;
            var response = Assert.IsType<OkObjectResult>(await controller.GetNotifications(
                true, NotificationCategory.Schedule, "match", cursor, pageSize: 1));
            var page = JsonSerializer.SerializeToElement(response.Value);
            Assert.Equal(3, page.GetProperty("UnreadCount").GetInt32());
            var counts = page.GetProperty("UnreadByCategory").EnumerateArray()
                .ToDictionary(x => (NotificationCategory)x.GetProperty("Category").GetInt32(), x => x.GetProperty("Count").GetInt32());
            Assert.Equal(2, counts[NotificationCategory.Schedule]);
            Assert.Equal(1, counts[NotificationCategory.General]);
            Assert.InRange(commands, 1, 2);
            return page;
        }

        var first = await ReadPage(null);
        Assert.True(first.GetProperty("HasMore").GetBoolean());
        var second = await ReadPage(first.GetProperty("NextCursor").GetString());
        Assert.False(second.GetProperty("HasMore").GetBoolean());
        Assert.NotEqual(first.GetProperty("Items")[0].GetProperty("Id").GetGuid(),
            second.GetProperty("Items")[0].GetProperty("Id").GetGuid());

        await controller.MarkAllRead(default);
        var empty = Assert.IsType<OkObjectResult>(await controller.GetNotifications(true, null, null));
        var payload = JsonSerializer.SerializeToElement(empty.Value);
        Assert.Equal(0, payload.GetProperty("UnreadCount").GetInt32());
        Assert.Empty(payload.GetProperty("UnreadByCategory").EnumerateArray());
    }

    [Fact]
    public async Task Inbox_localizes_system_templates_and_preserves_literal_messages()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var user = fixture.Sender.Id;
        var date = new DateOnly(2026, 12, 11);
        await NotificationService.SendToUserIdsAsync(fixture.Db, [user, user],
            NotificationText.Resource("Notifications.Templates.Experiments.NewSession"),
            NotificationText.Resource("Notifications.Templates.Experiments.NewSessionDetail", "物理实验", date, 1, 2),
            category: NotificationCategory.Schedule);
        await NotificationService.SendAsync(fixture.Db, user, "历史通知", "原文");
        await NotificationService.SendAsync(fixture.Db, fixture.CollegeRecipient.Id, "Other account", "Private");

        var controller = new NotificationsController(fixture.Db, new TestDataScope(user, fixture.FirstCollege.Id));
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            async Task<JsonElement[]> ReadInbox(string locale, string? keyword = null)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
                var response = Assert.IsType<OkObjectResult>(await controller.GetNotifications(null, null, keyword));
                return JsonSerializer.SerializeToElement(response.Value).GetProperty("Items").EnumerateArray().ToArray();
            }

            var english = await ReadInbox("en-US");
            Assert.Equal(2, english.Length);
            Assert.Contains(english, item => item.GetProperty("Title").GetString() == "历史通知");
            var englishTemplate = Assert.Single(english, item => item.GetProperty("Title").GetString() != "历史通知");
            Assert.Contains("物理实验", englishTemplate.GetProperty("Content").GetString());
            Assert.Contains("2026-12-11", englishTemplate.GetProperty("Content").GetString());
            var englishTitle = englishTemplate.GetProperty("Title").GetString();
            Assert.Single(await ReadInbox("en-US", englishTitle));

            var chinese = await ReadInbox("zh-CN");
            var chineseTemplate = Assert.Single(chinese, item => item.GetProperty("Id").GetGuid() == englishTemplate.GetProperty("Id").GetGuid());
            Assert.NotEqual(englishTitle, chineseTemplate.GetProperty("Title").GetString());
            Assert.Contains("物理实验", chineseTemplate.GetProperty("Content").GetString());
            var originalTitle = chineseTemplate.GetProperty("Title").GetString();
            var match = Assert.Single(await ReadInbox("en-US", originalTitle));
            Assert.Equal(englishTitle, match.GetProperty("Title").GetString());
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public async Task User_can_save_preferences_without_changing_another_account()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        fixture.Db.NotificationPreferences.Add(new NotificationPreference
        {
            UserId = fixture.CollegeRecipient.Id,
            EmailEnabled = false,
            WebPushEnabled = true
        });
        await fixture.Db.SaveChangesAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(fixture.Sender.Id, fixture.FirstCollege.Id));

        var result = await controller.SavePreferences(
            new SaveNotificationPreferenceRequest(
                true, false, true, 21 * 60, 8 * 60, "Asia/Shanghai", "en-us"),
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        var own = await fixture.Db.NotificationPreferences.SingleAsync(
            x => x.UserId == fixture.Sender.Id);
        var other = await fixture.Db.NotificationPreferences.SingleAsync(
            x => x.UserId == fixture.CollegeRecipient.Id);
        Assert.True(own.EmailEnabled);
        Assert.False(own.WebPushEnabled);
        Assert.Equal(21 * 60, own.QuietStartMinute);
        Assert.False(other.EmailEnabled);
        Assert.True(other.WebPushEnabled);
        Assert.Equal("en-US", own.DeliveryCulture);
        Assert.Null(other.DeliveryCulture);

        var earlierClient = new SaveNotificationPreferenceRequest(
            false, false, true, 21 * 60, 8 * 60, "Asia/Shanghai");
        Assert.IsType<NoContentResult>(await controller.SavePreferences(earlierClient, CancellationToken.None));
        Assert.Equal("en-US", own.DeliveryCulture);
        Assert.IsType<BadRequestObjectResult>(await controller.SavePreferences(
            earlierClient with { DeliveryCulture = "fr-FR" }, CancellationToken.None));
        Assert.Equal("en-US", own.DeliveryCulture);
    }

    [Fact]
    public async Task External_delivery_uses_recipient_language_and_falls_back_for_literal_messages()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var users = new[] { fixture.Sender.Id, fixture.CollegeRecipient.Id };
        fixture.Db.NotificationPreferences.Add(new NotificationPreference
        {
            UserId = users[0], DeliveryCulture = "en-US"
        });
        await NotificationService.SendToUserIdsAsync(fixture.Db, users,
            NotificationText.Resource("Notifications.Templates.Experiments.NewSession"),
            NotificationText.Resource("Notifications.Templates.Experiments.NewSessionDetail",
                "物理实验", new DateOnly(2026, 12, 11), 1, 2));
        await NotificationService.SendAsync(fixture.Db, users[0], "旧通知", "发送时的原文");

        foreach (var notification in await fixture.Db.Notifications.AsNoTracking().ToListAsync())
        {
            var delivery = new NotificationDelivery
            {
                NotificationId = notification.Id,
                Notification = notification,
                UserId = notification.UserId,
                TargetKey = "test"
            };
            var (title, content) = await NotificationDeliveryWorker.ResolveDeliveryTextAsync(
                fixture.Db, delivery, CancellationToken.None);
            if (notification.UserId == users[0] && notification.Title != "旧通知")
            {
                Assert.Equal("New lab session", title);
                Assert.StartsWith("A session for “物理实验”", content);
            }
            else
            {
                Assert.Equal(notification.Title, title);
                Assert.Equal(notification.Content, content);
            }
        }
    }

    [Fact]
    public async Task Push_subscription_rejects_arbitrary_hosts_and_accepts_allowed_provider()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var deliveryOptions = Options.Create(new NotificationDeliveryOptions
        {
            WebPush = new WebPushDeliveryOptions
            {
                Enabled = true,
                Subject = "mailto:test@example.edu",
                PublicKey = "public-key",
                PrivateKey = "private-key"
            }
        });
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(fixture.Sender.Id, fixture.FirstCollege.Id),
            deliveryOptions: deliveryOptions)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        controller.Request.Headers.UserAgent = "Test Browser";

        var rejected = await controller.SavePushSubscription(
            new SaveWebPushSubscriptionRequest(
                "https://example.org/push", new string('p', 32), new string('a', 16), null),
            CancellationToken.None);
        var accepted = await controller.SavePushSubscription(
            new SaveWebPushSubscriptionRequest(
                "https://fcm.googleapis.com/fcm/send/test", new string('p', 32), new string('a', 16), null),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(rejected);
        Assert.IsType<OkObjectResult>(accepted);
        var subscription = await fixture.Db.WebPushSubscriptions.SingleAsync();
        Assert.Equal(fixture.Sender.Id, subscription.UserId);
        Assert.Equal("Test Browser", subscription.UserAgent);
    }

    [Fact]
    public async Task Delivery_worker_records_suppressed_provider_without_losing_inbox_message()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        fixture.Db.NotificationPreferences.Add(new NotificationPreference
        {
            UserId = fixture.Sender.Id,
            EmailEnabled = true,
            WebPushEnabled = false
        });
        fixture.Db.Notifications.Add(new Notification
        {
            UserId = fixture.Sender.Id,
            Title = "待外部投递",
            Content = "站内消息必须保留。"
        });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        var services = new ServiceCollection()
            .AddSingleton(fixture.Db)
            .BuildServiceProvider();
        var worker = new NotificationDeliveryWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new NotificationDeliveryOptions()),
            NullLogger<NotificationDeliveryWorker>.Instance);

        await worker.RunOnceAsync(CancellationToken.None);

        var notification = await fixture.Db.Notifications.SingleAsync();
        var delivery = await fixture.Db.NotificationDeliveries.SingleAsync();
        Assert.NotNull(notification.ExternalDeliveryPlannedAt);
        Assert.Equal(NotificationDeliveryState.Suppressed, delivery.State);
        Assert.Equal(NotificationChannel.Email, delivery.Channel);
        Assert.Contains("尚未配置", delivery.LastError);
    }

    [Fact]
    public async Task Disabled_email_leaves_existing_pending_delivery_untouched()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var notification = new Notification { UserId = fixture.Sender.Id, Title = "待发送", Content = "内容", ExternalDeliveryPlannedAt = DateTime.UtcNow };
        fixture.Db.Notifications.Add(notification);
        fixture.Db.NotificationDeliveries.Add(new NotificationDelivery { Notification = notification, UserId = fixture.Sender.Id,
            Channel = NotificationChannel.Email, TargetKey = "queued", NextAttemptAt = DateTime.UtcNow.AddMinutes(-1) });
        fixture.Db.NotificationSystemSettings.Add(new Jiaowu.Api.Domain.System.NotificationSystemSetting {
            Id = NotificationSettings.SettingId, EmailEnabled = false, EmailFromAddress = "", EmailFromName = "", MaxAttempts = 5 });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        using var services = new ServiceCollection().AddSingleton(fixture.Db).BuildServiceProvider();
        var worker = new NotificationDeliveryWorker(services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new NotificationDeliveryOptions { Email = new EmailDeliveryOptions { Enabled = true } }),
            NullLogger<NotificationDeliveryWorker>.Instance);
        await worker.RunOnceAsync(CancellationToken.None);
        var delivery = await fixture.Db.NotificationDeliveries.SingleAsync();
        Assert.Equal(NotificationDeliveryState.Pending, delivery.State);
        Assert.Equal(0, delivery.AttemptCount);
    }

    [Fact]
    public async Task Enabling_email_requires_configured_smtp_and_valid_sender()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var settings = new NotificationSettings(fixture.Db, Options.Create(new NotificationDeliveryOptions()));
        var controller = new NotificationSettingsController(fixture.Db, settings);
        Assert.IsType<BadRequestObjectResult>(await controller.Put(new(true, "sender@example.com", "教务处", 5), CancellationToken.None));
        Assert.Empty(await fixture.Db.NotificationSystemSettings.ToListAsync());
    }

    [Fact]
    public async Task Delivery_worker_keeps_external_channels_opt_in()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        fixture.Db.Notifications.Add(new Notification
        {
            UserId = fixture.Sender.Id,
            Title = "仅站内提醒",
            Content = "用户未主动开启外部渠道。"
        });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();
        var services = new ServiceCollection()
            .AddSingleton(fixture.Db)
            .BuildServiceProvider();
        var worker = new NotificationDeliveryWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new NotificationDeliveryOptions()),
            NullLogger<NotificationDeliveryWorker>.Instance);

        await worker.RunOnceAsync(CancellationToken.None);

        var notification = await fixture.Db.Notifications.SingleAsync();
        Assert.NotNull(notification.ExternalDeliveryPlannedAt);
        Assert.Empty(await fixture.Db.NotificationDeliveries.ToListAsync());
    }

    [Theory]
    [InlineData("2026-10-29T13:30:00Z", "2026-10-29T23:00:00Z")]
    [InlineData("2026-10-28T23:30:00Z", "2026-10-28T23:30:00Z")]
    public void Quiet_hours_delay_only_notifications_inside_the_window(
        string nowValue,
        string expectedValue)
    {
        var preference = new NotificationPreference
        {
            UserId = Guid.NewGuid(),
            QuietHoursEnabled = true,
            QuietStartMinute = 21 * 60,
            QuietEndMinute = 7 * 60,
            TimeZoneId = "Asia/Shanghai"
        };

        var actual = QuietHours.NextAllowedAt(
            DateTime.Parse(nowValue).ToUniversalTime(), preference);

        Assert.Equal(DateTime.Parse(expectedValue).ToUniversalTime(), actual);
    }

    [Fact]
    public void Send_message_request_validation_metadata_is_compatible_with_mvc_record_binding()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers()
            .AddApplicationPart(typeof(NotificationsController).Assembly);

        using var serviceProvider = services.BuildServiceProvider();
        var objectValidator = serviceProvider.GetRequiredService<IObjectModelValidator>();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = serviceProvider
        };
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor(),
            new ModelStateDictionary());
        var request = new SendMessageRequest(
            "校内通知",
            "<p>这是一条用于验证请求模型绑定的通知。</p>");

        var exception = Record.Exception(() =>
            objectValidator.Validate(actionContext, null, string.Empty, request));

        Assert.Null(exception);
        Assert.True(actionContext.ModelState.IsValid);
    }

    [Fact]
    public async Task College_administrator_can_only_send_to_enabled_users_in_own_college()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.CollegeAdmin));

        var result = await controller.Send(
            new SendMessageRequest(
                "学院通知",
                "请按时完成教学材料提交。"),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var notifications = await fixture.Db.Notifications
            .Include(x => x.MessageDispatch)
            .ToListAsync();
        Assert.Equal(
            new[]
            {
                fixture.ClassStudentUser.Id,
                fixture.CollegeRecipient.Id,
                fixture.TeacherUser.Id
            }.Order(),
            notifications.Select(x => x.UserId).Order());
        var dispatch = Assert.Single(
            notifications.Select(x => x.MessageDispatch).Distinct());
        Assert.Equal("第一学院全院成员", dispatch!.AudienceName);
        Assert.Equal(3, dispatch.RecipientCount);
    }

    [Fact]
    public async Task Teacher_can_send_notice_only_to_own_teaching_class()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.TeacherUser.Id,
                fixture.FirstCollege.Id,
                SystemRoles.Teacher));

        var result = await controller.Send(
            new SendMessageRequest(
                "课程资料提醒",
                "请在规定时间内完成课程资料提交。",
                fixture.OwnTask.Id),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var notification = Assert.Single(await fixture.Db.Notifications
            .Include(x => x.MessageDispatch)
            .ToListAsync());
        Assert.Equal(fixture.ClassStudentUser.Id, notification.UserId);
        Assert.Equal(NotificationCategory.General, notification.Category);
        Assert.Null(notification.LinkUrl);
        Assert.Equal(
            MessageAudienceType.TeachingTask,
            notification.MessageDispatch!.AudienceType);

        fixture.Db.Notifications.Remove(notification);
        fixture.Db.MessageDispatches.Remove(notification.MessageDispatch);
        await fixture.Db.SaveChangesAsync();

        var forbiddenTask = await controller.Send(
            new SendMessageRequest(
                "越权消息",
                "不应发送。",
                fixture.OtherTask.Id),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(forbiddenTask);
        Assert.Empty(await fixture.Db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task School_administrator_reaches_all_enabled_accounts_except_self()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.AcademicAdmin));

        var result = await controller.Send(
            new SendMessageRequest(
                "全校通知",
                "本周五进行系统维护。"),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var recipientIds = await fixture.Db.Notifications
            .Select(x => x.UserId)
            .ToListAsync();
        Assert.DoesNotContain(fixture.Sender.Id, recipientIds);
        Assert.DoesNotContain(fixture.DisabledRecipient.Id, recipientIds);
        Assert.Contains(fixture.CollegeRecipient.Id, recipientIds);
        Assert.Contains(fixture.OutsideRecipient.Id, recipientIds);
        Assert.Contains(fixture.TeacherUser.Id, recipientIds);
        Assert.Contains(fixture.ClassStudentUser.Id, recipientIds);
    }

    [Fact]
    public async Task School_administrator_can_filter_recipients_by_college()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.AcademicAdmin));

        var result = await controller.Send(
            new SendMessageRequest(
                "第二学院通知",
                "<p><strong>仅发送</strong>给第二学院。</p>",
                RecipientMode: MessageRecipientMode.Filtered,
                RecipientFilter: new MessageRecipientFilter(
                    CollegeId: fixture.SecondCollege.Id)),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var notification = Assert.Single(
            await fixture.Db.Notifications.ToListAsync());
        Assert.Equal(fixture.OutsideRecipient.Id, notification.UserId);
        var dispatch = await fixture.Db.MessageDispatches.SingleAsync();
        Assert.Equal(MessageAudienceType.Custom, dispatch.AudienceType);
        Assert.Equal("指定学院", dispatch.AudienceName);
    }

    [Fact]
    public async Task College_administrator_cannot_select_recipient_outside_college()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.CollegeAdmin));

        var result = await controller.Send(
            new SendMessageRequest(
                "越权消息",
                "<p>不应发送。</p>",
                RecipientMode: MessageRecipientMode.Selected,
                RecipientUserIds: [fixture.OutsideRecipient.Id]),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await fixture.Db.Notifications.ToListAsync());
        Assert.Empty(await fixture.Db.MessageDispatches.ToListAsync());
    }

    [Fact]
    public async Task Administrator_can_send_rich_content_larger_than_legacy_limit()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.AcademicAdmin));
        var content = $"<h2>教学安排</h2><p>{new string('内', 1500)}</p>";

        var result = await controller.Send(
            new SendMessageRequest(
                "富文本通知",
                content,
                RecipientMode: MessageRecipientMode.Selected,
                RecipientUserIds: [fixture.ClassStudentUser.Id]),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var notification = await fixture.Db.Notifications.SingleAsync();
        Assert.Equal(content, notification.Content);
        Assert.Equal(fixture.ClassStudentUser.Id, notification.UserId);
    }

    [Fact]
    public async Task Mark_all_read_only_updates_the_current_users_unread_notifications()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        fixture.Db.Notifications.AddRange(
            new Notification
            {
                UserId = fixture.Sender.Id,
                Title = "当前用户未读",
                Content = "应被标为已读。"
            },
            new Notification
            {
                UserId = fixture.Sender.Id,
                Title = "当前用户已读",
                Content = "应保持已读。",
                IsRead = true
            },
            new Notification
            {
                UserId = fixture.CollegeRecipient.Id,
                Title = "其他用户未读",
                Content = "不应被修改。"
            });
        await fixture.Db.SaveChangesAsync();

        var controller = new NotificationsController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.AcademicAdmin));

        var result = await controller.MarkAllRead(CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        var notifications = await fixture.Db.Notifications.AsNoTracking()
            .OrderBy(x => x.Title)
            .ToListAsync();
        Assert.All(
            notifications.Where(x => x.UserId == fixture.Sender.Id),
            notification => Assert.True(notification.IsRead));
        Assert.False(Assert.Single(
            notifications,
            x => x.UserId == fixture.CollegeRecipient.Id).IsRead);
    }

    [Fact]
    public async Task Publishing_course_grades_automatically_notifies_roster_students()
    {
        await using var fixture = await NotificationFixture.CreateAsync();
        var studentId = await fixture.Db.Students
            .Where(x => x.UserId == fixture.ClassStudentUser.Id)
            .Select(x => x.Id)
            .SingleAsync();
        var sheet = new GradeSheet
        {
            TeachingTaskId = fixture.OwnTask.Id,
            Status = GradeSheetStatus.Approved,
            Records =
            [
                new GradeRecord
                {
                    StudentId = studentId,
                    RegularScore = 88,
                    FinalScore = 92,
                    TotalScore = 90.8m,
                    GradePoint = 4
                }
            ]
        };
        fixture.Db.GradeSheets.Add(sheet);
        await fixture.Db.SaveChangesAsync();
        fixture.Db.ChangeTracker.Clear();

        var controller = new GradesController(
            fixture.Db,
            new TestDataScope(
                fixture.Sender.Id,
                fixture.FirstCollege.Id,
                SystemRoles.AcademicAdmin));

        Assert.IsType<NoContentResult>(await controller.Publish(
            sheet.Id,
            CancellationToken.None));

        var notification = Assert.Single(await fixture.Db.Notifications
            .Where(x => x.UserId == fixture.ClassStudentUser.Id)
            .ToListAsync());
        Assert.Equal("成绩已发布", notification.Title);
        Assert.Contains("《测试课程》", notification.Content);
        var translation = Assert.Single(await fixture.Db.Set<NotificationTranslation>()
            .Where(x => x.NotificationId == notification.Id).ToListAsync());
        Assert.Equal("en-US", translation.Culture);
        Assert.Contains("测试课程", translation.Content);
        Assert.NotEqual(notification.Title, translation.Title);
        Assert.DoesNotContain("90.8", notification.Content);
        Assert.Equal(NotificationCategory.Grade, notification.Category);
        Assert.Equal("/grades", notification.LinkUrl);
    }

    private sealed class TestDataScope(
        Guid userId,
        Guid? collegeId,
        params string[] roles) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId,
            "测试发送人",
            collegeId,
            EffectiveDataScopeResolver.Resolve(roles),
            roles.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private sealed class NotificationFixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;

        private NotificationFixture(
            SqliteConnection connection,
            AppDbContext db,
            College firstCollege,
            College secondCollege,
            ApplicationUser sender,
            ApplicationUser collegeRecipient,
            ApplicationUser outsideRecipient,
            ApplicationUser disabledRecipient,
            ApplicationUser teacherUser,
            ApplicationUser classStudentUser,
            TeachingTask ownTask,
            TeachingTask otherTask)
        {
            this.connection = connection;
            Db = db;
            FirstCollege = firstCollege;
            SecondCollege = secondCollege;
            Sender = sender;
            CollegeRecipient = collegeRecipient;
            OutsideRecipient = outsideRecipient;
            DisabledRecipient = disabledRecipient;
            TeacherUser = teacherUser;
            ClassStudentUser = classStudentUser;
            OwnTask = ownTask;
            OtherTask = otherTask;
        }

        public AppDbContext Db { get; }
        public College FirstCollege { get; }
        public College SecondCollege { get; }
        public ApplicationUser Sender { get; }
        public ApplicationUser CollegeRecipient { get; }
        public ApplicationUser OutsideRecipient { get; }
        public ApplicationUser DisabledRecipient { get; }
        public ApplicationUser TeacherUser { get; }
        public ApplicationUser ClassStudentUser { get; }
        public TeachingTask OwnTask { get; }
        public TeachingTask OtherTask { get; }

        public static async Task<NotificationFixture> CreateAsync(Action<string>? onCommand = null)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection);
            if (onCommand != null)
                options.LogTo(onCommand, [RelationalEventId.CommandExecuted]);
            var db = new AppDbContext(options.Options);
            await db.Database.EnsureCreatedAsync();

            var firstCollege = new College
            {
                Code = "C01",
                Name = "第一学院"
            };
            var secondCollege = new College
            {
                Code = "C02",
                Name = "第二学院"
            };
            var users = Enumerable.Range(1, 6)
                .Select(index => new ApplicationUser
                {
                    Id = Guid.NewGuid(),
                    UserName = $"user{index}",
                    NormalizedUserName = $"USER{index}",
                    DisplayName = $"用户{index}",
                    CollegeId = index == 3 ? secondCollege.Id : firstCollege.Id,
                    IsEnabled = index != 4
                })
                .ToArray();
            var sender = users[0];
            var collegeRecipient = users[1];
            var outsideRecipient = users[2];
            var disabledRecipient = users[3];
            var teacherUser = users[4];
            var classStudentUser = users[5];

            var major = new Major
            {
                Code = "M01",
                Name = "测试专业",
                CollegeId = firstCollege.Id,
                DegreeType = "本科",
                SchoolingYears = 4
            };
            var administrativeClass = new AdministrativeClass
            {
                Code = "CL01",
                Name = "测试行政班",
                MajorId = major.Id,
                Grade = 2025
            };
            var student = new Student
            {
                StudentNumber = "20250001",
                Name = "测试学生",
                AdministrativeClassId = administrativeClass.Id,
                EnrollmentYear = 2025,
                EnrollmentDate = new DateOnly(2025, 9, 1),
                UserId = classStudentUser.Id
            };
            var teacher = new Teacher
            {
                TeacherNumber = "T001",
                Name = "测试教师",
                CollegeId = firstCollege.Id,
                UserId = teacherUser.Id
            };
            var term = new AcademicTerm
            {
                Code = "2025-A",
                Name = "2025 秋季学期",
                AcademicYear = "2025-2026",
                Season = TermSeason.Autumn,
                StartDate = new DateOnly(2025, 9, 1),
                EndDate = new DateOnly(2026, 1, 20),
                IsCurrent = true
            };
            var course = new Course
            {
                Code = "COURSE-1",
                Name = "测试课程",
                CollegeId = firstCollege.Id,
                Credits = 2,
                TotalHours = 32,
                LectureHours = 32,
                PracticeHours = 0,
                Nature = CourseNature.MajorRequired,
                AssessmentMethod = AssessmentMethod.Examination
            };
            var ownTask = new TeachingTask
            {
                TaskNumber = "TASK-1",
                Name = "测试课程教学班",
                AcademicTermId = term.Id,
                CourseId = course.Id,
                Capacity = 30,
                Status = TeachingTaskStatus.Published
            };
            ownTask.Teachers.Add(new TeachingTaskTeacher
            {
                TeachingTaskId = ownTask.Id,
                TeacherId = teacher.Id,
                IsPrimary = true
            });
            ownTask.Classes.Add(new TeachingTaskClass
            {
                TeachingTaskId = ownTask.Id,
                AdministrativeClassId = administrativeClass.Id
            });
            var otherTask = new TeachingTask
            {
                TaskNumber = "TASK-2",
                Name = "其他教学班",
                AcademicTermId = term.Id,
                CourseId = course.Id,
                Capacity = 30,
                Status = TeachingTaskStatus.Published
            };

            db.AddRange(firstCollege, secondCollege, term);
            db.Users.AddRange(users);
            await db.SaveChangesAsync();
            db.Add(major);
            await db.SaveChangesAsync();
            db.Add(course);
            await db.SaveChangesAsync();
            db.Add(teacher);
            await db.SaveChangesAsync();
            db.Add(administrativeClass);
            await db.SaveChangesAsync();
            db.AddRange(student, ownTask, otherTask);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            return new NotificationFixture(
                connection,
                db,
                firstCollege,
                secondCollege,
                sender,
                collegeRecipient,
                outsideRecipient,
                disabledRecipient,
                teacherUser,
                classStudentUser,
                ownTask,
                otherTask);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}

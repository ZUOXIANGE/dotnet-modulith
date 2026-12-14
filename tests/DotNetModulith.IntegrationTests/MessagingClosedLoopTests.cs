using DotNetCore.CAP;
using DotNetModulith.Abstractions.Events;
using DotNetModulith.IntegrationTests.Fixtures;
using DotNetModulith.Modules.Fines.Domain;
using DotNetModulith.Modules.Fines.Infrastructure;
using DotNetModulith.Modules.Notifications.Domain;
using DotNetModulith.Modules.Notifications.Infrastructure;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotNetModulith.IntegrationTests;

/// <summary>
/// CAP + RabbitMQ 消息闭环集成测试。
/// 验证「Outbox 落库 → RabbitMQ 投递 → 跨模块订阅者消费落库」的完整链路，
/// 覆盖 Fines 与 Notifications 两个下游模块对同一事件的扇出消费。
/// </summary>
[Collection("Messaging api collection")]
public sealed class MessagingClosedLoopTests : IClassFixture<MessagingApiWebApplicationFactory>
{
    private static readonly TimeSpan ConsumeTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly MessagingApiWebApplicationFactory _factory;

    public MessagingClosedLoopTests(MessagingApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PublishBookOverdue_ShouldCreateFineAndOverdueNotification()
    {
        var ct = TestContext.Current.CancellationToken;

        await _factory.EnsureMessagingReadyAsync(ct);

        var borrowingRecordId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        const int overdueDays = 5;

        await PublishAsync(
            nameof(BookOverdueIntegrationEvent),
            new BookOverdueIntegrationEvent(
                borrowingRecordId,
                Guid.NewGuid(),
                "闭环测试图书",
                memberId,
                "闭环测试会员",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-overdueDays)),
                overdueDays),
            ct);

        var fine = await WaitForAsync(
            provider => provider.GetRequiredService<FinesDbContext>()
                .Fines.FirstOrDefaultAsync(x => x.BorrowingRecordId == borrowingRecordId, ct),
            ct);

        fine.Should().NotBeNull("OverdueFineSubscriber 应在 CAP 消费 BookOverdueIntegrationEvent 后创建罚款");
        fine!.Reason.Should().Be(FineReason.Overdue);
        fine.Status.Should().Be(FineStatus.Unpaid);
        fine.Amount.Should().Be(overdueDays * 1.00m);

        var notification = await WaitForAsync(
            provider => provider.GetRequiredService<NotificationsDbContext>()
                .Notifications.FirstOrDefaultAsync(x => x.RecipientId == memberId.ToString(), ct),
            ct);

        notification.Should().NotBeNull("Notifications 模块的 BorrowingEventSubscriber 应消费同一事件");
        notification!.Type.Should().Be(NotificationType.Overdue);
        notification.Content.Should().Contain("闭环测试图书");
    }

    [Fact]
    public async Task PublishBookBorrowed_ShouldCreateBorrowNotification()
    {
        var ct = TestContext.Current.CancellationToken;

        await _factory.EnsureMessagingReadyAsync(ct);

        var borrowingRecordId = Guid.NewGuid();
        var memberId = Guid.NewGuid();

        await PublishAsync(
            nameof(BookBorrowedIntegrationEvent),
            new BookBorrowedIntegrationEvent(
                borrowingRecordId,
                Guid.NewGuid(),
                "闭环测试图书",
                memberId,
                "闭环测试会员",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30))),
            ct);

        var notification = await WaitForAsync(
            provider => provider.GetRequiredService<NotificationsDbContext>()
                .Notifications.FirstOrDefaultAsync(x => x.RecipientId == memberId.ToString(), ct),
            ct);

        notification.Should().NotBeNull("BorrowingEventSubscriber 应消费 BookBorrowedIntegrationEvent");
        notification!.Type.Should().Be(NotificationType.BorrowDue);
        notification.Title.Should().Be("借阅成功");
    }

    private async Task PublishAsync<T>(string name, T content, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var publisher = scope.ServiceProvider.GetRequiredService<ICapPublisher>();
        await publisher.PublishAsync(name, content, cancellationToken: ct);
    }

    /// <summary>
    /// 轮询等待订阅者副作用落地，超时返回 null 由断言给出明确失败信息
    /// </summary>
    private async Task<T?> WaitForAsync<T>(Func<IServiceProvider, Task<T?>> probe, CancellationToken ct)
        where T : class
    {
        var deadline = DateTimeOffset.UtcNow.Add(ConsumeTimeout);

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            using (var scope = _factory.Services.CreateScope())
            {
                var result = await probe(scope.ServiceProvider);
                if (result is not null)
                {
                    return result;
                }
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                return null;
            }

            await Task.Delay(PollInterval, ct);
        }
    }
}

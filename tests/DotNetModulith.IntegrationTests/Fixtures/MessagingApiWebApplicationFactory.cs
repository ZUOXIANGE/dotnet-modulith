using DotNetModulith.Modules.Users;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNetModulith.IntegrationTests.Fixtures;

/// <summary>
/// 使用真实 PostgreSQL 与 RabbitMQ 的 WebApplicationFactory，用于验证 CAP 闭环
/// </summary>
public sealed class MessagingApiWebApplicationFactory : TestWebApplicationFactoryBase
{
    private readonly RabbitMqFixture _rabbitMqFixture = new();
    private TestEnvironmentVariables? _runtimeEnvironmentVariables;
    private bool _usersModuleInitialized;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Integration");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDistributedCache>();
            services.AddDistributedMemoryCache();
        });
    }

    /// <summary>
    /// CAP 消费组队列名，与各模块订阅者声明的 Group 及 Cap:Version 对应
    /// </summary>
    private static readonly string[] ConsumerQueues =
        ["fines.v1", "notifications.v1", "reservation.v1", "reports.v1"];

    private static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(60);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await _rabbitMqFixture.InitializeAsync();

        _runtimeEnvironmentVariables = MessagingTestRuntimeConfiguration.Create(ConnectionString, _rabbitMqFixture);
        _runtimeEnvironmentVariables.Apply();
    }

    /// <summary>
    /// 启动宿主并等待全部 CAP 消费队列完成绑定与消费注册
    /// 消息在队列绑定前发布会被 topic exchange 静默丢弃，测试必须在发布前调用本方法
    /// </summary>
    /// <param name="ct">取消令牌</param>
    public async Task EnsureMessagingReadyAsync(CancellationToken ct)
    {
        _ = Services;
        await _rabbitMqFixture.WaitForConsumerQueuesAsync(ConsumerQueues, ReadinessTimeout, ct);
    }

    public async Task ResetDatabaseAsync()
    {
        await DbFixture.ResetAsync();
        _usersModuleInitialized = false;
    }

    public async Task InitializeUsersModuleAsync()
    {
        if (_usersModuleInitialized)
        {
            return;
        }

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.SeedUsersModuleAsync();
        _usersModuleInitialized = true;
    }

    public override async ValueTask DisposeAsync()
    {
        _runtimeEnvironmentVariables?.Clear();

        await _rabbitMqFixture.DisposeAsync();
        await base.DisposeAsync();
    }
}

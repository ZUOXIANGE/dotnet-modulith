using DotNetCore.CAP;
using DotNetCore.CAP.Internal;
using DotNetCore.CAP.Persistence;
using DotNetCore.CAP.Transport;

namespace DotNetModulith.IntegrationTests.Fixtures;

/// <summary>
/// CAP 发布者的空实现，用于测试环境中替代 RabbitMQ。
/// 业务服务通过 <c>Database.BeginTransaction(_capPublisher, autoCommit: false)</c> 开启 CAP 事务，
/// 该扩展会用 <see cref="ICapPublisher.ServiceProvider"/> 构造 <c>PostgreSqlCapTransaction</c>，
/// 因此这里必须提供可解析 <see cref="IDispatcher"/> 的服务提供者，否则事务开启即抛异常。
/// </summary>
internal sealed class NullCapPublisher : ICapPublisher
{
    public IServiceProvider ServiceProvider { get; } = new NullCapServiceProvider();

    public ICapTransaction? Transaction { get; set; }

    public Task PublishAsync<T>(string name, T? contentObj, string? callbackName = null, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task PublishAsync<T>(string name, T? contentObj, IDictionary<string, string?> headers, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public void Publish<T>(string name, T? contentObj, string? callbackName = null) { }

    public void Publish<T>(string name, T? contentObj, IDictionary<string, string?> headers) { }

    public Task PublishDelayAsync<T>(TimeSpan delayTime, string name, T? contentObj, IDictionary<string, string?> headers, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task PublishDelayAsync<T>(TimeSpan delayTime, string name, T? contentObj, string? callbackName = null, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public void PublishDelay<T>(TimeSpan delayTime, string name, T? contentObj, IDictionary<string, string?> headers) { }

    public void PublishDelay<T>(TimeSpan delayTime, string name, T? contentObj, string? callbackName = null) { }
}

/// <summary>
/// 仅供 CAP 事务构造使用的最小服务提供者
/// </summary>
internal sealed class NullCapServiceProvider : IServiceProvider
{
    private static readonly NullCapDispatcher Dispatcher = new();

    public object? GetService(Type serviceType)
        => serviceType == typeof(IDispatcher) ? Dispatcher : null;
}

/// <summary>
/// 丢弃所有消息的空分发器，避免测试环境依赖 RabbitMQ
/// </summary>
internal sealed class NullCapDispatcher : IDispatcher
{
    public ValueTask EnqueueToPublish(MediumMessage message) => ValueTask.CompletedTask;

    public ValueTask EnqueueToExecute(MediumMessage message, ConsumerExecutorDescriptor? descriptor = null) => ValueTask.CompletedTask;

    public Task EnqueueToScheduler(MediumMessage message, DateTime publishTime, object? transaction = null) => Task.CompletedTask;

    public ValueTask StartAsync(CancellationToken stoppingToken) => ValueTask.CompletedTask;

    public void Dispose()
    {
    }
}

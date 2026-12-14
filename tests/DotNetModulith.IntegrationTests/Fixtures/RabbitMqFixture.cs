using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Testcontainers.RabbitMq;
using Xunit;

namespace DotNetModulith.IntegrationTests.Fixtures;

/// <summary>
/// RabbitMQ测试容器夹具，提供独立的RabbitMQ消息代理实例用于集成测试
/// </summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container = new RabbitMqBuilder("rabbitmq:3-management-alpine")
        .WithUsername("guest")
        .WithPassword("guest")
        .WithPortBinding(15672, true)
        .WithCleanUp(true)
        .Build();

    /// <summary>
    /// RabbitMQ主机名
    /// </summary>
    public string HostName => "localhost";

    /// <summary>
    /// RabbitMQ映射端口
    /// </summary>
    public int Port => _container.GetMappedPublicPort(5672);

    /// <summary>
    /// RabbitMQ管理端映射端口
    /// </summary>
    public int ManagementPort => _container.GetMappedPublicPort(15672);

    /// <summary>
    /// AMQP连接字符串
    /// </summary>
    public string ConnectionString => $"amqp://guest:guest@{HostName}:{Port}";

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    /// <summary>
    /// 等待指定消费队列完成声明、绑定并存在活跃消费者
    /// CAP 的 ConsumerRegister 在宿主启动后异步完成队列绑定与 BasicConsume，
    /// 在此之前发布到 topic exchange 的消息因无匹配 binding 会被直接丢弃
    /// </summary>
    /// <param name="queueNames">需要就绪的队列名（CAP 队列名即消费组名）</param>
    /// <param name="timeout">等待超时时间</param>
    /// <param name="ct">取消令牌</param>
    public async Task WaitForConsumerQueuesAsync(
        IReadOnlyCollection<string> queueNames,
        TimeSpan timeout,
        CancellationToken ct)
    {
        using var client = new HttpClient
        {
            BaseAddress = new Uri($"http://{HostName}:{ManagementPort}")
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes("guest:guest")));

        var pending = new HashSet<string>(queueNames, StringComparer.Ordinal);
        var deadline = DateTimeOffset.UtcNow.Add(timeout);

        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();

            foreach (var name in pending.ToArray())
            {
                using var response = await client.GetAsync(
                    $"/api/queues/%2F/{Uri.EscapeDataString(name)}",
                    ct);

                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

                if (document.RootElement.TryGetProperty("consumers", out var consumers)
                    && consumers.GetInt32() > 0)
                {
                    pending.Remove(name);
                }
            }

            if (pending.Count == 0)
            {
                return;
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException(
                    $"等待 CAP 消费者队列就绪超时，未就绪队列：{string.Join(", ", pending)}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }
}

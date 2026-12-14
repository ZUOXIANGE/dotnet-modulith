# 定时任务开发说明

本文档说明如何在 `DotNetModulith` 项目中编写、注册、验证一个基于 `TickerQ` 的定时任务。

本项目的定时任务不是通过 `BackgroundService` 手工轮询，而是统一使用：

- `TickerQ` 负责任务调度与执行
- 独立的 `tickerqdb` 数据库存储任务定义与执行记录
- `CAP` 负责跨模块集成事件发布
- `OpenTelemetry` 负责任务执行链路观测

## 1. 当前实现概览

项目中已有两个任务：

| 任务 | 所属模块 | 默认 Cron（6 段含秒） | 说明 |
|------|---------|----------------------|------|
| `OverdueDetectionJob` | Borrowing | `0 */5 * * * *` | 扫描逾期借阅记录，标记逾期并发布 `BookOverdueIntegrationEvent` |
| `ReservationExpiryJob` | Reservation | `0 */10 * * * *` | 扫描过期预约，标记过期并发布 `ReservationExpiredIntegrationEvent` |

关键代码位置：

- 任务实现：`src/DotNetModulith.Modules.Borrowing/Application/Jobs/OverdueDetectionJob.cs`
- 任务实现：`src/DotNetModulith.Modules.Reservation/Application/Jobs/ReservationExpiryJob.cs`
- 任务配置：`src/DotNetModulith.Modules.*/Application/Jobs/*Options.cs`
- 调度注册：`src/DotNetModulith.JobHost/JobHostServiceCollectionExtensions.cs`
- 调度库上下文：`src/DotNetModulith.JobHost/Infrastructure/TickerQSchedulerDbContext.cs`

职责分工：

- `Job` 只负责「扫描 + 决策 + 发布事件」
- 状态更新与事件发布放在同一个事务中
- 后续通知、罚款等联动逻辑交给其他模块通过事件订阅处理

## 2. 什么时候适合写定时任务

适合：

- 周期性扫描数据并触发业务动作
- 定时补偿、超时关闭、过期清理
- 周期性汇总、对账、刷新缓存
- 需要持久化执行记录和失败重试的后台任务

不适合：

- 一个 HTTP 请求内就应该同步完成的逻辑
- 可以由领域事件立即驱动的逻辑
- 需要高频短周期、且更适合消息队列消费的任务

## 3. 目录放在哪里

放在业务模块的 `Application/Jobs` 目录下：

```text
src/DotNetModulith.Modules.Borrowing/
  Application/
    Jobs/
      OverdueDetectionJob.cs
      OverdueDetectionOptions.cs
```

原因：

- 任务属于应用层用例，不属于 `Api` 或 `JobHost` 入口层
- 任务通常会编排仓储、事件发布、状态更新
- 配置项和任务实现放在一起更容易维护

## 4. 如何编写一个 Job

### 4.1 创建任务类

任务类使用普通 `class`，不需要继承基类。

**重要（TickerQ 11 变更）**：`[TickerFunction]` 不再接受 cron 参数，
Cron 表达式统一在 `JobHost` 通过 `options.SeedCronTickers(...)` 声明。

```csharp
using Microsoft.Extensions.Logging;
using TickerQ.Utilities.Base;

namespace DotNetModulith.Modules.Example.Application.Jobs;

public sealed class ExampleJob
{
    /// <summary>
    /// TickerQ 函数名，同时作为 SeedCronTickers 的默认键
    /// </summary>
    public const string FunctionName = "Example.Run";

    /// <summary>
    /// 默认调度表达式（6 段含秒）
    /// </summary>
    public const string DefaultCronExpression = "0 */10 * * * *";

    private readonly ILogger<ExampleJob> _logger;

    public ExampleJob(ILogger<ExampleJob> logger) => _logger = logger;

    [TickerFunction(FunctionName)]
    public async Task ExecuteAsync(TickerFunctionContext context, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Example job started. TickerId: {TickerId}", context.Id);

        await Task.CompletedTask;
    }
}
```

命名建议：

- 函数名使用 `模块名.任务名`，例如 `Borrowing.OverdueDetection`
- 名称要稳定，避免频繁改名（TickerQ 会按名称做指纹对账）

### 4.2 注册任务与配置

在模块的 `*ServiceCollectionExtensions` 中注册：

```csharp
services.AddScoped<ExampleJob>();
services.Configure<ExampleJobOptions>(configuration.GetSection(ExampleJobOptions.SectionName));
```

### 4.3 在 JobHost 声明 Cron

在 `JobHostServiceCollectionExtensions.AddJobHostServices` 的 `AddTickerQ` 中：

```csharp
options.SeedCronTickers((crons, serviceProvider) =>
{
    var config = serviceProvider.GetRequiredService<IConfiguration>();

    crons.Add(
        OverdueDetectionJob.FunctionName,
        config["Scheduling:OverdueDetectionCron"] ?? OverdueDetectionJob.DefaultCronExpression);

    crons.Add(
        ReservationExpiryJob.FunctionName,
        config["Scheduling:ReservationExpiryCron"] ?? ReservationExpiryJob.DefaultCronExpression);
});
```

表达式优先取配置，缺省时回落到模块内置默认值，避免缺少配置项导致启动失败。

## 5. 如何注入依赖

通过 DI 解析，优先注入：

- 模块公开服务接口（如 `IBookService`）
- 当前模块 `DbContext`
- `IOptions<T>` 配置
- `ILogger<T>`
- `ICapPublisher`

不建议：

- 在任务里直接 `new` 依赖
- 在任务里堆积过多跨模块调用
- 在任务里写 Controller 风格的参数校验逻辑

## 6. 如何做配置

任务配置放在独立 `Options` 类中，使用 `DataAnnotations` 校验：

```csharp
public sealed class OverdueDetectionOptions
{
    public const string SectionName = "OverdueDetection";

    [Range(1, 1000)]
    public int BatchSize { get; set; } = 100;
}
```

建议：

- 每个任务单独一个配置节
- 配置项只存「阈值、批次、开关」等业务参数
- 连接串、调度库等基础设施配置由宿主统一管理
- 不要在任务 Options 中放与该任务无关的参数
  （例如罚款单价属于 `OverdueFine` 配置节，由 Fines 模块的订阅者使用）

## 7. 数据库与事务

### 7.1 业务数据和调度数据分库

- 业务表在 `modulithdb`
- 调度表在 `tickerqdb`（schema `ticker`）

`MigrationService` 会同时迁移业务库与调度库。

### 7.2 状态更新必须可落库

各模块 `DbContext` 默认使用 `QueryTrackingBehavior.NoTracking`。
**任务中需要修改实体状态时，查询必须显式加 `AsTracking()`**，
否则 `SaveChangesAsync` 不会持久化变更，会导致任务反复重复处理同一批数据。

```csharp
var overdueRecords = await _dbContext.BorrowingRecords
    .AsTracking()
    .Where(x => x.Status == BorrowingStatus.Borrowed && x.DueDate < today)
    .OrderBy(x => x.DueDate)
    .Take(_options.BatchSize)
    .ToListAsync(cancellationToken);
```

### 7.3 状态更新与事件发布同事务

```csharp
foreach (var record in overdueRecords)
{
    record.MarkOverdue(today, DateTimeOffset.UtcNow);

    await _capPublisher.PublishAsync(
        nameof(BookOverdueIntegrationEvent),
        new BookOverdueIntegrationEvent(/* ... */),
        cancellationToken: cancellationToken);
}

await _dbContext.SaveChangesAsync(cancellationToken);
```

## 8. 如何发布跨模块事件

如果任务执行结果需要通知其他模块，不要直接调用其他模块内部服务，优先发布集成事件。

好处：

- 任务和下游模块解耦
- 失败重试交给消息系统
- 可以自然扩展多个订阅者

建议：

- 任务只负责「发现事实」
- 后续动作通过事件订阅者处理
- 订阅者必须幂等（CAP 会重试）

## 9. 可观测性

任务执行链路通过 `ServiceDefaults` 统一接入 OpenTelemetry。
建议至少记录：

- 任务开始/结束
- 匹配到的数据量
- 实际处理的数据量
- 失败异常
- 关键业务标签（阈值、批次、任务名）

## 10. 如何验证任务是否真正工作

### 10.1 看 Dashboard

访问 `{jobhost-base-url}/tickerq-dashboard`，可以看到已注册任务、执行状态与历史。

### 10.2 查调度库

```sql
select "Function", "Expression", "IsEnabled"
from ticker."CronTickers";

select count(*), max("ExecutionTime")
from ticker."CronTickerOccurrences";
```

### 10.3 查业务表

确认状态确实被更新，例如逾期记录是否变为 `Overdue`、
过期预约是否变为 `Expired`。若状态未变化，优先检查是否遗漏 `AsTracking()`。

### 10.4 查应用日志

搜索任务类名与集成事件名。

## 11. 编写定时任务时的约束与建议

### 建议遵循

- 任务逻辑保持幂等
- 使用配置而不是硬编码阈值
- 通过公开接口和应用层编排，不直接写杂乱 SQL
- 发布事件而不是直接跨模块调用
- 始终写日志
- 修改实体状态时显式 `AsTracking()`
- 为关键任务补集成测试

### 尽量避免

- 一个任务里写太多跨模块业务
- 任务里直接发 HTTP 调用其他模块接口
- 不带事务地「先更新状态、再发消息」
- 不做去重，导致重复通知
- 将调度表混入业务数据库

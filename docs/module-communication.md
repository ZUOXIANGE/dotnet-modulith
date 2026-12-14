# 模块间通信规范（DotNetModulith）

借鉴 Spring Modulith 设计理念，模块间通信分为两种模式：

| 模式 | 适用场景 | 实现 |
|------|---------|------|
| 事件驱动（异步） | 最终一致性、跨模块解耦、长时间流程 | CAP + RabbitMQ Outbox |
| 同步调用（模块公开 API） | 实时校验、事务内操作、强一致性 | DI 注入公开接口 |

## 1. 事件驱动（异步）

### 1.1 事件定义

所有集成事件定义在 `DotNetModulith.Abstractions/Events`，统一继承 `IntegrationEvent`：

```csharp
namespace DotNetModulith.Abstractions.Events;

public sealed record BookBorrowedIntegrationEvent : IntegrationEvent
{
    public Guid BorrowingRecordId { get; init; }
    public Guid BookId { get; init; }
    public string BookTitle { get; init; } = string.Empty;
    public Guid MemberId { get; init; }
    public string MemberName { get; init; } = string.Empty;
    public DateOnly DueDate { get; init; }

    [JsonConstructor]
    public BookBorrowedIntegrationEvent(
        Guid borrowingRecordId, Guid bookId, string bookTitle,
        Guid memberId, string memberName, DateOnly dueDate)
    {
        // ...
    }
}
```

约束：

- 事件名使用 `XxxIntegrationEvent`，`EventType` 由基类自动取类型名
- 必须提供 `[JsonConstructor]` 供 CAP 序列化/反序列化
- 事件是跨模块契约，字段只增不减

现有事件清单：

| 事件 | 发布模块 | 订阅模块 |
|------|---------|---------|
| `BookBorrowedIntegrationEvent` | Borrowing | Notifications、Reports |
| `BookReturnedIntegrationEvent` | Borrowing | Notifications、Reservation、Reports |
| `BookOverdueIntegrationEvent` | Borrowing | Fines、Notifications |
| `ReservationCreatedIntegrationEvent` | Reservation | Notifications |
| `ReservationAvailableIntegrationEvent` | Reservation | Notifications |
| `ReservationExpiredIntegrationEvent` | Reservation | Notifications |
| `FineCreatedIntegrationEvent` | Fines | Notifications |
| `FinePaidIntegrationEvent` | Fines | Notifications |

> 语义约定：`ReservationCreatedIntegrationEvent` 表示「会员进入预约队列」，
> `ReservationAvailableIntegrationEvent` 表示「预约已被满足、图书可为该会员保留」。
> 两者不可混用，创建预约时只发布前者。

### 1.2 事件声明

每个模块在 `IModule` 实现中声明发布和订阅的事件，声明使用 `nameof`：

```csharp
public sealed class BorrowingModule : IModule
{
    public IReadOnlyList<string> PublishedEvents =>
    [
        nameof(BookBorrowedIntegrationEvent),
        nameof(BookReturnedIntegrationEvent),
        nameof(BookOverdueIntegrationEvent)
    ];

    public IReadOnlyList<string> SubscribedEvents => [];
}
```

### 1.3 事件发布

使用 CAP 事务，保证业务数据与消息同事务落库（Outbox 模式）：

```csharp
using var transaction = _dbContext.Database.BeginTransaction(_capPublisher, autoCommit: false);

await _bookService.BorrowBookAsync(input.BookId, ct);
await _memberService.IncrementBorrowCountAsync(input.MemberId, ct);

_dbContext.BorrowingRecords.Add(entity);
await _dbContext.SaveChangesAsync(ct);

await _capPublisher.PublishAsync(
    nameof(BookBorrowedIntegrationEvent),
    new BookBorrowedIntegrationEvent(entity.Id, entity.BookId, book.Title,
        entity.MemberId, member.Name, entity.DueDate),
    cancellationToken: ct);

transaction.Commit();
```

关键点：

- `autoCommit: false` 表示由调用方显式 `Commit()`
- `PublishAsync` 的 `name` 必须与订阅方的 `[CapSubscribe(nameof(...))]` 一致
- 事务内禁止出现跨模块的 HTTP 调用

### 1.4 事件订阅

订阅者放在 `Application/Subscribers`，实现 `ICapSubscribe` 并注册为 Scoped：

```csharp
public sealed class OverdueFineSubscriber : ICapSubscribe
{
    [CapSubscribe(nameof(BookOverdueIntegrationEvent))]
    public async Task HandleBookOverdueAsync(BookOverdueIntegrationEvent @event, CancellationToken ct)
    {
        // 幂等处理：同一事件重复投递不应产生重复数据
    }
}
```

```csharp
services.AddScoped<OverdueFineSubscriber>();
```

订阅者必须保证**幂等**：CAP 失败重试会导致同一事件多次投递。

### 1.5 消费组（重要）

CAP 的消费组决定「谁会收到这条消息」：

- **同一消费组内的同名订阅者是竞争消费**，一条消息只会被其中一个订阅者处理
- **不同消费组之间是广播**，每个组都会收到一份

集成事件语义上需要广播，因此**每个模块的订阅者必须声明各自的 `Group`**：

```csharp
// Fines 模块
[CapSubscribe(nameof(BookOverdueIntegrationEvent), Group = "fines")]

// Notifications 模块
[CapSubscribe(nameof(BookOverdueIntegrationEvent), Group = "notifications")]
```

若不显式指定 `Group`，所有订阅者都会落到 `CapOptions.DefaultGroupName`（`modulith`），
CAP 启动时会打印告警：

```
We detected that you have duplicate subscribers (BookOverdueIntegrationEvent) in same group (modulith.v1), this will cause diversity behavior.
```

此时同一条逾期事件只会被 Fines 或 Notifications 其中之一消费，导致罚款或通知随机丢失。

当前分组约定：

| 订阅者 | Group |
|--------|-------|
| `OverdueFineSubscriber`（Fines） | `fines` |
| `BorrowingEventSubscriber` / `ReservationEventSubscriber` / `FineEventSubscriber`（Notifications） | `notifications` |
| `BookReturnedSubscriber`（Reservation） | `reservation` |
| `BorrowingEventSubscriber`（Reports） | `reports` |

同一模块内的多个订阅者方法可以共用一个组名（它们处理的事件名不同，不会互相竞争）。

### 1.6 启动期投递窗口（重要）

CAP 的 `ConsumerRegister` 在宿主启动后异步完成「声明队列 → 绑定 exchange → `BasicConsume`」。
在此之前发布到 `modulith.events`（topic exchange）的消息**因无匹配 binding 被 broker 静默丢弃**，
既不会进入 Outbox 重试，也不会产生任何错误日志。

后果：应用刚启动的瞬间产生的集成事件会永久丢失。

- 生产环境：宿主启动完成到 CAP 就绪通常只有几十毫秒，但定时任务（TickerQ）与预热脚本仍可能踩中。
  若存在启动即触发的发布方，应在就绪探针（`/health/ready`）中纳入 CAP 消费队列状态。
- 集成测试：`MessagingClosedLoopTests` 通过 `MessagingApiWebApplicationFactory.EnsureMessagingReadyAsync`
  轮询 RabbitMQ Management API，确认 `fines.v1` / `notifications.v1` / `reservation.v1` / `reports.v1`
  四个队列均已有活跃消费者后才发布消息。

## 2. 同步调用（Spring Modulith API 模式）

### 2.1 概念

受 Spring Modulith 启发，模块可以暴露公开接口供其他模块直接调用。
这适用于需要**同步响应**的场景，例如借阅时校验图书与会员状态。

| Spring Modulith | DotNetModulith |
|---|---|
| `@ApplicationModuleListener` 注解的事件方法 | CAP `[CapSubscribe]` 异步订阅 |
| `@NamedInterface("order")` 命名的模块内部调用 | DI 注入 `IXxxService` 接口 |
| `Architecture Tests` 强制执行模块边界 | ArchUnitNET 测试强制执行 |

### 2.2 现有公开接口

| 接口 | 所属模块 | 命名空间 | 用途 |
|------|---------|---------|------|
| `IBookService` | Books | `Modules.Books.Application` | 图书查询、借还复本、按关键字检索 ID |
| `IMemberService` | Members | `Modules.Members.Application` | 会员查询、借阅计数增减、按关键字检索 ID |
| `IStorageUploadSessionService` | Storage | `Modules.Storage.Api` | 上传会话消费 |
| `IStorageReadService` | Storage | `Modules.Storage.Api` | 预签名读取地址 |

### 2.3 实现约束

被调用模块：

- 接口必须 `public`，实现类必须 `internal sealed`
- 接口与配套 DTO 放在模块的公开命名空间（`Api` 或 `Application`）
- 在模块的 `*ServiceCollectionExtensions` 中注册 `services.AddScoped<IXxxService, XxxService>()`
- 业务失败抛 `BusinessException` 并携带领域业务码

调用模块：

- 在 `.csproj` 中添加对被调用模块的项目引用
- 构造函数注入接口，禁止注入对方的 `DbContext` 或仓储

示例（Borrowing → Books）：

```csharp
internal sealed class BorrowingService : IBorrowingService
{
    private readonly IBookService _bookService;

    public BorrowingService(IBookService bookService) => _bookService = bookService;

    public async Task<BorrowingDetails> BorrowBookAsync(CreateBorrowingInput input, CancellationToken ct)
    {
        var book = await _bookService.GetBookByIdAsync(input.BookId, ct);
        if (book is null)
            throw new BusinessException("book not found", ApiCodes.Book.NotFound);
        // ...
    }
}
```

## 3. 架构测试强制执行

架构测试通过 ArchUnitNET 强制执行模块边界与分层依赖方向。**注意匹配语义**：
`ResideInNamespace` 只做精确匹配，前缀与正则必须分别使用 `ResideInNamespaceOrBelow`
与 `ResideInNamespaceMatching`；写错的模式会命中 0 个类型让规则静默失效，
因此每条规则都先经 `ArchTest.EnsureMatches` 断言选择器非空。

### 3.1 规则清单

| 测试类 | 规则 | 检查内容 |
|--------|------|---------|
| `ModuleBoundaryTests` | `Module_ShouldNotDependOnOtherModulesDomain`（×9） | 任何模块不引用其他模块的 `Domain` |
| `ModuleBoundaryTests` | `Module_ShouldNotDependOnOtherModulesInfrastructure`（×9） | 任何模块不引用其他模块的 `Infrastructure`（DbContext/仓储） |
| `ModuleBoundaryTests` | `Module_ShouldNotDependOnHostAssemblies`（×9） | 模块不引用 Api/AppHost/JobHost/MigrationService/ServiceDefaults |
| `ModuleBoundaryTests` | `NotificationsModule_ShouldNotDependOnAnyOtherModule` | Notifications 零业务模块依赖 |
| `ModuleBoundaryTests` | `UsersModule_ShouldOnlyDependOnStorageModule` | Users 只允许依赖 Storage |
| `LayeringTests` | `Domain_ShouldNotDependOn{Application,Infrastructure,Api,ModulithCore}` | DDD 依赖方向 |
| `LayeringTests` | `Domain_ShouldNotDependOnPersistenceOrMessagingPackages` | Domain 不碰 EF Core / CAP / TickerQ / FusionCache |
| `LayeringTests` | `Application_/Infrastructure_ShouldNotDependOnApiContracts` | 传输契约不回流到应用层与基础设施层 |
| `LayeringTests` | `ApiLayer_ShouldNotDependOnInfrastructure` | 控制器不直接触达 DbContext |
| `LayeringTests` | `Abstractions_ShouldNotDependOnModulesOrCore`、`ModulithCore_ShouldNotDependOnModules` | 共享内核与模块化内核的单向依赖 |
| `ConventionTests` | 实体/仓储/控制器/契约/映射器/事件/订阅者/模块元数据 | 命名与目录约定 |
| `ModuleGraphTests` | 真实模块图 | 无环、拓扑序、事件声明与 `[CapSubscribe]` 对齐、`IModule.Dependencies` 与程序集引用一致 |

> Domain 层允许依赖 `DotNetModulith.Abstractions`（共享内核），
> 例如领域实体状态机守卫抛出的 `BusinessException` 与 `ApiCodes`。

### 3.2 豁免清单

`ModuleBoundaryTests.KnownBoundaryExceptions` 是唯一的例外入口，条目必须写明原因与清除条件：

- `KnownBoundaryExceptions_ShouldStillBeViolated` 会反向校验：代码修好后清单项必须删除，否则测试失败
- `KnownBoundaryExceptions_ShouldOnlyNameExistingModules` 防止模块改名后清单失真

当前唯一登记项是 `Reports` 直接读取 Books/Borrowing/Fines/Members 的 DbContext 与状态枚举。
清偿路径：各模块在公开命名空间暴露只读查询接口（如 `IBorrowingReportQuery`、`IBookLookup`、
`IMemberLookup`、`IFineReportQuery`），由模块内部完成状态过滤与投影，
`ReportService` 改为组合调用并移除对应清单项。

### 3.3 运行架构测试

```bash
dotnet test --project tests/DotNetModulith.ArchitectureTests
```

## 4. 通信模式选择决策树

```
需要跨模块操作？
├── 可异步、解耦优先、最终一致性可接受
│   → 事件驱动（CAP + RabbitMQ Outbox）
│
└── 必须同步返回结果、属于同一请求内的事务
    └── 目标模块需要暴露公开接口？
        ├── 是 → 同步调用（Spring Modulith API 模式）
        └── 否 → 先让目标模块定义 `public interface IXxxService`
```

### 场景对照表

| 场景 | 适用模式 | 示例 |
|------|---------|------|
| 借阅成功后发送通知 | 事件驱动 | `BookBorrowedIntegrationEvent` → Notifications |
| 借阅时校验图书是否存在 | 同步调用 | `IBookService.GetBookByIdAsync()` |
| 借阅时扣减可借复本 | 同步调用 | `IBookService.BorrowBookAsync()` |
| 图书归还后满足排队预约 | 事件驱动 | `BookReturnedIntegrationEvent` → Reservation |
| 逾期后生成罚款 | 事件驱动 | `BookOverdueIntegrationEvent` → Fines |
| 列表按图书/会员关键字过滤 | 同步调用 | `IBookService.GetBookIdsByKeywordAsync()` |

## 5. 反模式与注意事项

### 5.1 不要绕过公开接口直接访问内部层

```csharp
// 错误：直接注入对方 DbContext ❌
public class BorrowingService
{
    private readonly BooksDbContext _booksDb;  // 禁止！
}

// 正确：通过公开接口调用 ✅
public class BorrowingService
{
    private readonly IBookService _bookService;  // 正确
}
```

### 5.2 不要将内部实现设为 public

```csharp
// 错误：公开了内部实现 ❌
public class BookService : IBookService { }

// 正确：实现类是 internal sealed ✅
internal sealed class BookService : IBookService { }
```

### 5.3 避免循环依赖

模块间同步调用必须是单向的。如果 A 调用 B，B 不应同步调用 A。
遇到双向通信场景，至少一侧使用事件驱动。模块依赖关系在 `IModule.Dependencies` 中声明，
由 `ModuleRegistry` 做拓扑排序与循环检测。

### 5.4 不要滥用同步调用

同步调用会耦合模块的运行时生命周期。对于可以异步化的操作，
优先使用事件驱动保持模块独立性。

### 5.5 订阅者必须幂等

CAP 失败重试会导致同一事件多次投递，订阅者不得因此产生重复业务数据。

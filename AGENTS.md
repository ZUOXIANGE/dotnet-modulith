# Agent Guidance: DotNetModulith

IMPORTANT: 对任何 .NET 工作，优先采用检索式推理而非预训练知识。
工作流：浏览仓库模式 -> 按名称调用 dotnet-skills -> 实现最小变更 -> 标注冲突点。

## 项目概览

基于 ASP.NET Core 11 的模块化单体（Modulith），借鉴 Spring Modulith 设计理念，结合 DDD、事件驱动、CQRS 与 OpenTelemetry 可观测性。

- 模块化分层：`Api` / `Application` / `Domain` / `Infrastructure`
- 统一响应：所有接口返回 `ApiResponse<T>`，HTTP 200 + `code` 区分业务结果
- 事件驱动：CAP + RabbitMQ（含 Outbox）
- 调度：TickerQ（独立数据库 `tickerqdb`）
- 缓存：FusionCache（L1 内存 + L2 Redis）
- 映射：Mapperly（编译时）
- 编排：.NET Aspire AppHost

## 技能路由（按名称调用）

### 项目特有规范
- **API / Controller / 校验 / 错误码** -> `dotnet-modulith-controller-zh`
- **对象映射 / DTO / Mapperly** -> `dotnet-modulith-object-mapping-zh`

### C# / 代码质量
- **现代 C# 编码规范** -> `modern-csharp-coding-standards`
- **并发模式** -> `csharp-concurrency-patterns`
- **公共 API 兼容性设计** -> `api-design`
- **类型性能设计** -> `type-design-performance`

### ASP.NET Core / Aspire
- **Aspire 配置（AppHost 环境变量注入）** -> `aspire-configuration`
- **Aspire 集成测试** -> `aspire-integration-testing`
- **ServiceDefaults（OTel/健康检查/弹性）** -> `aspire-service-defaults`
- **邮件测试（Mailpit）** -> `mailpit-integration`

### 数据访问
- **EF Core 最佳实践** -> `efcore-patterns`
- **数据库性能** -> `database-performance`

### DI / 配置
- **依赖注入组织** -> `dependency-injection-patterns`
- **Options 模式与配置验证** -> `microsoft-extensions-configuration`

### 测试
- **Testcontainers 集成测试** -> `testcontainers-integration-tests`
- **快照测试（Verify）** -> `snapshot-testing`
- **Blazor UI 测试（Playwright）** -> `playwright-blazor-testing`
- **Playwright CI 缓存** -> `playwright-ci-caching`

### 质量门禁（修改代码后建议执行）
- **LLM 代码反作弊检测** -> `dotnet-slopwatch`（每次 .cs/.csproj/.props 变更后）
- **CRAP 风险分析** -> `crap-analysis`（复杂代码新增/修改测试后）

### 构建与基础设施
- **项目结构与构建配置** -> `dotnet-project-structure`
- **NuGet 包管理（CPM）** -> `package-management`
- **本地工具管理** -> `dotnet-local-tools`
- **EditorConfig 规范** -> `dotnet-editorconfig`
- **HTTPS 开发证书修复** -> `dotnet-devcert-trust`

### 可观测性
- **OpenTelemetry 插桩** -> `OpenTelemetry-NET-Instrumentation`

### 序列化
- **序列化方案选择** -> `serialization`

### 其他
- **MJML 邮件模板** -> `mjml-email-templates`
- **邮件快照测试** -> `verify-email-snapshots`
- **ILSpy 反编译** -> `ilspy-decompile`

## 关键项目约定（速查）

| 领域      | 约定                                                         |
| --------- | ------------------------------------------------------------ |
| 响应格式  | `ApiResponse<T>`，统一 HTTP 200，`code` 区分业务结果         |
| 响应头    | 业务码同步写入 `X-Biz-Code`，与 body `code` 严格一致（`ApiHeaderNames`）；新增响应出口必须一并写入 |
| 错误码    | `ApiCodes.Common/Auth/User/Book/Member/Borrowing/Reservation/Fine` 分层常量 |
| 实体命名  | 数据库实体统一 `*Entity` 后缀                                |
| 请求/响应 | `*Request` / `*Response`                                     |
| 命令/查询 | `*Command` / `*Query`，处理器 `*Handler`                     |
| 控制器    | `[ApiController]` + `[Route("api/...")]`，返回强类型         |
| 模型校验  | DataAnnotations，失败统一 `ApiCodes.Common.ValidationFailed` |
| 业务异常  | `BusinessException`（含 `Code`），全局中间件统一转换为 200 + 业务码 |
| 模块注册  | `IModule` 接口，`IServiceCollection.Add*()` 扩展方法         |
| 模块通信  | 事件驱动（CAP+RabbitMQ），同步调用（Spring Modulith API 模式） |
| 数据库    | 业务库 `modulithdb`，调度库 `tickerqdb`（独立）              |
| 映射器    | `Api/Mappings`（接口层）、`Application/Mappings`（应用层）   |
| XML 注释  | `summary/param/returns` 末尾不使用句号                       |
| 启动方式  | 统一 `dotnet run --project src/DotNetModulith.AppHost`       |

## 模块间通信（Spring Modulith 模式）

### 事件驱动（异步）

- 模块发布/订阅集成事件，通过 CAP + RabbitMQ Outbox 保证最终一致性
- 事件定义在 `Abstractions/Events`，在 `IModule.PublishedEvents` / `SubscribedEvents` 声明
- 订阅者放在 `Application/Subscribers`

### 同步调用（模块公开 API）

借鉴 Spring Modulith 的模块间直接调用模式：

- 被调用模块在公开命名空间（`Api` 或 `Application`）定义 `public interface IXxxService` + 配套 DTO
- 实现类标记 `internal sealed`，外部模块无法直接实例化
- 模块在 `*ServiceCollectionExtensions` 中注册 `services.AddScoped<IXxxService, XxxService>()`
- 调用模块添加项目引用指向被调用模块，构造函数注入接口
- 业务失败抛 `BusinessException` 并携带领域业务码
- **架构测试强制执行**：模块不得引用其他模块的 `Domain` / `Infrastructure`；
  `Notifications` 不引用任何其他模块；`Users` 仅允许引用 `Storage` 的公开接口（头像上传/读取）；
  `Reports` 的跨模块 DbContext 读取已登记为显式豁免，清偿后必须删除（见 `KnownBoundaryExceptions`）

现有公开接口：`IBookService`、`IMemberService`（`Application` 命名空间）、
`IStorageUploadSessionService`、`IStorageReadService`（`Api` 命名空间）。
详见 `docs/module-communication.md`。

## 测试约定

| 项目                   | 框架                                          | 覆盖范围                                       |
| ---------------------- | --------------------------------------------- | ---------------------------------------------- |
| UnitTests              | xunit.v3 + FluentAssertions                   | 领域实体状态机、统一响应契约、集成事件         |
| ArchitectureTests      | xunit.v3 + ArchUnitNET（`.xUnitV3` 变体）     | 模块边界、DDD 分层、命名与结构约定、模块图      |
| IntegrationTests       | xunit.v3 + Testcontainers + WebApplicationFactory | HTTP 契约、业务规则、CAP 消息闭环          |

- 测试运行器：`global.json` 中 `test.runner = Microsoft.Testing.Platform`，
  `dotnet test` 必须用 `--project` 指定目标，平台参数写在 `--` 之后
- 集成测试整程序集关闭并行（`[assembly: Parallelization(Mode = ParallelMode.None)]`），
  因为多个测试类共享同一组容器与同一个 `WebApplicationFactory`
- 领域层状态机守卫必须抛 `BusinessException` 并携带领域业务码，禁止抛 `InvalidOperationException`
  （会被全局处理器映射为 `ApiCodes.Common.InternalError`）
- 使用 CAP 事务的服务在测试中依赖 `ICapPublisher.ServiceProvider` 可解析 `IDispatcher`，
  测试替身必须提供最小服务提供者

## 前端约定（`frontend/`）

| 项目      | 技术                                     | 覆盖范围                                       |
| --------- | ---------------------------------------- | ---------------------------------------------- |
| 源码      | Vue 3.5 + TypeScript 6 + Naive UI 2.45   | 12 个业务页面 + 3 个通用组件                   |
| 构建      | Vite 8 + vue-tsc                         | `npm run typecheck` / `npm run build`          |
| E2E       | Playwright                               | 登录、图书、读者、借还、预约、罚款、通知、报表、权限 |

- **会话失效按业务码判断**：后端将 401 归一化为 HTTP 200 + `code: 401`，
  前端不得再判 `response.status === 401`，必须判业务码
  （`ApiCodes.Common.Unauthorized` / `ApiCodes.Auth.InvalidToken`）
- **业务码文案集中维护**：`src/utils/apiCodes.ts` 与后端 `ApiCodes` 保持一致，
  视图统一用 `resolveCodeMessage(code, msg)` 生成提示，禁止直接展示后端英文 `msg`
- **登出必须通知后端**：先 `POST /api/auth/logout` 吊销 Redis 会话，再清理本地状态
- **naive-ui 日期选择器**：`v-model:formatted-value` 不得传空字符串，
  2.45+ 会抛 `RangeError: Invalid time value` 导致整个弹窗 setup 失败，空值必须用 `null`
- **E2E 不依赖外部基础设施**：`/api/**` 由 `e2e/support/mockApi.ts` 内存态模拟层应答，
  新增用例时同步扩充该模拟层，不要引入容器依赖

## 参考文档

- 认证鉴权与 RBAC：`docs/auth-rbac.md`
- 错误码约定：`docs/api-error-codes.md`
- 开发规范：`docs/development-standards.md`
- 模块间通信：`docs/module-communication.md`
- 定时任务：`docs/scheduled-jobs.md`

# 认证鉴权与 RBAC 说明

本文档基于当前代码实现整理项目中的用户认证、接口鉴权与 RBAC 落地方式，并说明如何把同一套权限模型扩展到新增模块。

## 1. 当前实现概览

项目当前已经实现了一套完整的基于 JWT 的认证与基于权限声明的授权链路，核心代码集中在：

- `src/DotNetModulith.Api/Program.cs`
- `src/DotNetModulith.Modules.Users/UsersServiceCollectionExtensions.cs`
- `src/DotNetModulith.Modules.Users/Application/UserIdentityService.cs`
- `src/DotNetModulith.Modules.Users/Application/Auth/JwtBearerEventsFactory.cs`
- `src/DotNetModulith.Modules.Users/Application/Auth/JwtSessionValidator.cs`
- `src/DotNetModulith.Modules.Users/Application/Auth/PermissionAuthorizationHandler.cs`
- `src/DotNetModulith.Modules.Users/Domain/UserPermissions.cs`
- `src/DotNetModulith.Abstractions/Authorization/PermissionCodes.cs`
- `src/DotNetModulith.Modules.Users/Infrastructure/UsersDbContext.cs`

当前状态可以概括为：

- 已实现 `JWT Bearer Authentication`
- 已实现 `User -> Role -> Permission` 的 RBAC 数据模型
- 已实现 `会话级失效` 与 `TokenVersion` 双重令牌失效控制
- 已实现按 `Permission` 动态注册授权策略
- 除 `AuthController` / `CaptchaController` / `HealthController` 外，所有对外控制器均已启用权限校验
- 认证失败与越权统一返回 `HTTP 200` + `ApiCodes.Common.Unauthorized` / `ApiCodes.Common.Forbidden`

## 2. 认证流程是怎么实现的

### 2.1 服务注册入口

API 启动时在 `Program.cs` 中注册认证鉴权：

- `builder.Services.AddUsersAuthentication(builder.Configuration);`
- `app.UseAuthentication();`
- `app.UseAuthorization();`

其中 `AddUsersAuthentication()` 位于 `UsersServiceCollectionExtensions.cs`，负责：

- 读取 `Authentication:Jwt` 配置
- 配置 `JwtBearer` 认证方案
- 关闭 `RequireHttpsMetadata`
- 设置 `Issuer`、`Audience`、`SecretKey`、过期校验
- 遍历所有权限点并动态注册同名授权策略

### 2.2 JWT 配置来源

JWT 配置定义在：

- `src/DotNetModulith.Modules.Users/Application/Auth/JwtOptions.cs`

配置节点在：

- `src/DotNetModulith.Api/appsettings.json`

配置结构如下：

```json
"Authentication": {
  "Jwt": {
    "Issuer": "dotnet-modulith",
    "Audience": "dotnet-modulith-api",
    "SecretKey": "DotNetModulith-Development-Key-2026",
    "AccessTokenLifetimeMinutes": 120
  }
}
```

### 2.3 登录流程

登录入口是 `POST /api/auth/login`，由 `AuthController.Login()` 调用 `IUserIdentityService.LoginAsync()` 完成。

登录时的主要步骤：

1. 根据用户名查询 `users.users`
2. 校验用户是否存在
3. 校验用户是否启用
4. 使用 `PasswordHasher<ModuleUser>` 校验密码哈希
5. 生成新的 `sessionId`
6. 调用 `JwtTokenFactory.CreateAccessToken()` 签发访问令牌
7. 记录 `LastLoginAt`
8. 向 `users.user_sessions` 写入一条会话记录
9. 返回 `accessToken`、过期时间和当前用户信息

这意味着当前实现不是“只认 JWT 签名”的纯无状态方案，而是“JWT + 服务端会话表”的混合方案。

## 3. JWT 中放了什么声明

`JwtTokenFactory` 在签发令牌时写入了以下声明：

- `sub`: 用户 Id
- `nameidentifier`: 用户 Id
- `unique_name`: 用户名
- `name`: 显示名
- `email`: 邮箱
- `jti`: 当前会话 Id
- `modulith_session_id`: 当前会话 Id
- `modulith_token_version`: 用户当前令牌版本

需要注意的一点：

- 初次签发 JWT 时，并没有把角色和权限直接写进 Token
- 角色和权限是在 `OnTokenValidated` 阶段，通过数据库重新查询后补进 `ClaimsPrincipal`

这样做的好处是：

- 权限变更不依赖等待旧 Token 自然过期
- 可通过数据库中的角色和权限关系实时重建当前授权上下文
- 能与会话表、TokenVersion 一起形成更可靠的失效机制

## 4. 请求进入后的鉴权流程

### 4.1 JWT 基础校验

`JwtBearer` 先完成标准校验：

- 签名是否合法
- `Issuer` 是否匹配
- `Audience` 是否匹配
- 是否过期

### 4.2 自定义会话校验

标准 JWT 校验通过后，`JwtBearerEventsFactory.Create()` 中的 `OnTokenValidated` 会继续调用 `IJwtSessionValidator.ValidateAsync()`。

这里会再次校验：

- 用户 Id 是否存在
- `sessionId` 是否存在
- `tokenVersion` 是否可解析
- 用户是否仍然存在
- 用户是否为启用状态
- 数据库中的 `TokenVersion` 是否和 Token 声明一致
- `users.user_sessions` 中是否仍然存在该会话
- 会话是否已被撤销

只要其中任意一步失败，请求就会被判定为未授权。

### 4.3 权限声明注入

当会话有效时，系统会重新构造 `ClaimsPrincipal`，附加：

- `ClaimTypes.Role`: 用户拥有的角色名
- `modulith_permission`: 用户通过角色聚合得到的权限码

因此后续控制器上的 `[Authorize]` 和 `[Authorize(Policy = "...")]` 实际依赖的是“数据库实时重建后的 Claims”，而不是登录时写死在 JWT 中的角色权限。

## 5. 令牌为什么可以被强制失效

当前实现同时使用了两套机制。

### 5.1 会话表撤销

`users.user_sessions` 记录每次登录签发的 `TokenId`、签发时间、过期时间、撤销时间和撤销原因。

下列操作会直接撤销会话：

- 当前用户主动登出 `LogoutAsync`
- 管理员强制登出他人 `ForceLogoutAsync`
- 修改密码 `ChangeCurrentPasswordAsync`
- 重置密码 `ResetPasswordAsync`

### 5.2 TokenVersion 失效

`ModuleUser.TokenVersion` 会参与 Token 声明，并在校验时与数据库做比对。

下列操作会提升 `TokenVersion`：

- 设置密码 `SetPassword`
- 强制登出 `ForceLogoutAsync`
- 禁用用户 `SetUserStatusAsync(false, ...)`

这样即使某些旧会话记录未被及时消费，只要 `TokenVersion` 不匹配，旧 Token 仍会整体失效。

## 6. RBAC 模型是怎么建的

当前 RBAC 采用标准的三层关系：

- 用户 `ModuleUser`
- 角色 `Role`
- 权限 `Permission`

关系表为：

- `users.user_roles`: 用户和角色多对多
- `users.role_permissions`: 角色和权限多对多

配套表还有：

- `users.users`
- `users.roles`
- `users.user_sessions`

数据库映射位于：

- `src/DotNetModulith.Modules.Users/Infrastructure/UsersDbContext.cs`

权限编码的唯一来源是 `DotNetModulith.Abstractions/Authorization/PermissionCodes.cs`，
`UserPermissions` 与各模块的 `*Permissions` 静态类只是对它的引用或等价常量。

当前权限分组：

| 分组 | 权限码 |
|------|--------|
| 用户管理 | `users.view` `users.create` `users.edit` `users.delete` `users.assign-roles` |
| 角色管理 | `roles.view` `roles.create` `roles.edit` `roles.delete` |
| 图书管理 | `books.view` `books.create` `books.edit` `books.delete` `books.import` `books.barcode` |
| 分类管理 | `categories.view` `categories.create` `categories.edit` `categories.delete` |
| 读者管理 | `members.view` `members.create` `members.edit` `members.delete` `members.groups.*` |
| 借阅管理 | `borrowing.view` `borrowing.borrow` `borrowing.return` `borrowing.renew` `borrowing.mark-lost` `borrowing.rules.*` |
| 预约管理 | `reservation.view` `reservation.create` `reservation.cancel` `reservation.fulfill` |
| 罚款管理 | `fines.view` `fines.create` `fines.pay` `fines.waive` `fines.rules.*` |
| 报表统计 | `reports.view` `reports.export` |
| 文件存储 | `storage.view` `storage.upload` `storage.delete` |
| 通知管理 | `notifications.view` `notifications.create` `notifications.send` `notifications.delete` |
| 其他 | `audit.view` `modules.view` |

`GET /api/roles/permissions` 返回完整权限目录（`UserPermissions.Definitions`），
包含权限码、显示名、分组与说明。

系统启动时会自动种子两个角色与两个账号：

| 角色 | 用户名 | 初始密码 | 权限 |
|------|--------|---------|------|
| `Admin` | `admin` | `Admin@123456` | `UserPermissions.All`（全部权限） |
| `Librarian` | `librarian` | `Library@123456` | 图书/读者/借阅/预约/罚款/报表/通知/存储等业务权限 |

种子逻辑见 `src/DotNetModulith.Modules.Users/Application/Auth/UsersModuleSeeder.cs`。

## 7. 授权策略是怎么和权限点绑定的

在 `AddUsersAuthentication()` 中，系统会遍历 `UserPermissions.All`，为每个权限点注册一个同名策略。

例如：

- 权限码 `users.view`
- 对应策略名也是 `users.view`

每个策略包含两层要求：

- `RequireAuthenticatedUser()`
- `PermissionRequirement(permission)`

真正的权限判断由 `PermissionAuthorizationHandler` 完成，它只做一件事：

- 检查当前 `ClaimsPrincipal` 是否包含 `modulith_permission = 指定权限码`

所以这里的核心思想是：

- 策略名就是权限码
- 控制器声明策略
- 授权处理器检查权限声明

## 8. 当前哪些接口已经接入 RBAC

### 8.1 仅要求登录的接口

| 控制器 | 接口 | 保护方式 |
|--------|------|---------|
| `AuthController` | `POST /api/auth/login` | `[AllowAnonymous]` |
| `CaptchaController` | `GET /api/auth/captcha` | `[AllowAnonymous]` |
| `AuthController` | `POST /api/auth/logout` | `[Authorize]` |
| `AuthController` | `GET /api/auth/me` | `[Authorize]` |
| `AuthController` | `GET /api/auth/avatar-access-url` | `[Authorize]` |
| `AuthController` | `POST /api/auth/change-password` | `[Authorize]` |
| `AuthController` | `PUT /api/auth/avatar` | `[Authorize]` |
| `HealthController` | `/health` `/alive` `/startup` `/ready` | 匿名，保留真实 HTTP 状态码 |

### 8.2 按权限策略保护的接口

| 控制器 | 路由前缀 | 使用权限 |
|--------|---------|---------|
| `UsersController` | `/api/users` | `users.view` `users.create` `users.edit` `users.assign-roles` |
| `RolesController` | `/api/roles` | `roles.view` `roles.create` `roles.edit` |
| `BooksController` | `/api/books` | `books.view` `books.create` `books.edit` `books.delete` |
| `CategoriesController` | `/api/categories` | `categories.view` `categories.create` `categories.edit` `categories.delete` |
| `MembersController` | `/api/members` | `members.view` `members.create` `members.edit` `members.delete` |
| `BorrowingsController` | `/api/borrowings` | `borrowing.view` `borrowing.borrow` `borrowing.return` `borrowing.renew` `borrowing.mark-lost` |
| `ReservationsController` | `/api/reservations` | `reservation.view` `reservation.create` `reservation.cancel` `reservation.fulfill` |
| `FinesController` | `/api/fines` | `fines.view` `fines.create` `fines.pay` `fines.waive` |
| `NotificationsController` | `/api/notifications` | `notifications.view` `notifications.create` |
| `ReportsController` | `/api/reports` | `reports.view` |
| `StorageController` | `/api/storage` | `storage.view` `storage.upload` |
| `ModulesController` | `/api/modules` | `modules.view` |

各模块控制器通过本模块的 `*Permissions` 静态类声明策略，
这些常量值与 `PermissionCodes` 保持一致。

## 9. 新增模块如何接入 RBAC

1. 在 `PermissionCodes` 中新增权限码常量
2. 在 `UserPermissions.Definitions` 中补充权限目录项（编码、显示名、分组、说明）
3. 在模块内新增 `XxxPermissions` 静态类引用这些编码
4. 在控制器上使用 `[Authorize(Policy = XxxPermissions.XxxView)]`
5. 如需限制种子角色，在 `UsersModuleSeeder` 的角色权限清单中补充

`AddUsersAuthentication()` 会遍历 `UserPermissions.All` 为每个权限码注册同名策略，
因此新增权限码无需手工注册策略。

## 10. 如何把 RBAC 应用到新增模块

推荐沿用当前项目已经实现的模式，不要为每个模块再造一套授权体系。
具体步骤见第 9 节：新增权限码 → 补充权限目录 → 模块内 `*Permissions` 引用 → 控制器声明策略。

按模块职责拆分权限时，建议至少区分「查看」与「写操作」，
写操作可按动作继续细分（例如 `borrowing.borrow` / `borrowing.return` / `borrowing.renew`）。

通过角色聚合模块权限时，可复用现有的角色管理接口：

- `GET /api/roles`：角色列表
- `POST /api/roles`：创建角色
- `PUT /api/roles/{roleId}`：编辑角色
- `PUT /api/roles/{roleId}/permissions`：更新角色权限
- `PUT /api/users/{userId}/roles`：为用户分配角色

## 11. 为新模块补充集成测试

建议新增测试覆盖以下场景：

- 未登录访问模块接口返回 `ApiCodes.Common.Unauthorized`
- 已登录但缺少权限返回 `ApiCodes.Common.Forbidden`
- 拥有权限时访问成功
- 修改角色权限后重新请求生效
- 强制登出、禁用用户、重置密码后旧 Token 失效

现有参考实现：`tests/DotNetModulith.IntegrationTests/UsersApiTests.cs`。

## 12. 当前实现的优点

- 不是简单的前端保存 JWT，而是有服务端会话撤销能力
- 角色和权限在请求时实时从数据库装载，权限变更更容易生效
- 通过 `TokenVersion` 避免密码修改、账号禁用后的旧 Token 继续可用
- 策略名直接复用权限码，控制器使用简单
- 角色、权限、用户管理能力已经具备，扩展到其他模块的成本较低
- 认证与越权失败统一走 `HTTP 200 + 业务码`，与全局响应契约一致

## 13. 当前实现的限制

- 登录签发时未把角色权限直接放入 JWT，每次请求都需要访问数据库
  （已通过 `IUserAuthCache` 做缓存，见 `AuthCacheOptions`）
- 权限目录集中维护在 `UserPermissions.Definitions`，模块增多后需要考虑是否按模块拆分文件
- 各模块的 `*Permissions` 静态类与 `PermissionCodes` 存在常量重复，
  新增权限码时需要同步两处

## 14. 一句话总结

当前项目已经具备一套可用的认证鉴权内核：

- 认证用 `JWT Bearer`
- 会话有效性靠 `user_sessions + token_version`
- 授权采用 `User -> Role -> Permission`
- 控制器通过 `[Authorize(Policy = 权限码)]` 落地
- 鉴权失败统一返回 `HTTP 200` + `ApiCodes.Common.Unauthorized` / `ApiCodes.Common.Forbidden`

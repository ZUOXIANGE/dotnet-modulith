# 图书馆管理系统 - 前端

基于 Vue 3 + TypeScript + Naive UI + Vite 构建的后台管理前端。

## 技术栈

| 类别      | 技术                    | 版本    |
| --------- | ----------------------- | ------- |
| 框架      | Vue 3 (Composition API) | 3.5     |
| 语言      | TypeScript              | 6.0     |
| UI 组件库 | Naive UI                | 2.45    |
| 路由      | Vue Router              | 5.7     |
| 状态管理  | Pinia                   | 4.1     |
| 构建工具  | Vite                    | 8.4     |
| 图标      | @vicons/ionicons5       | 0.13    |
| 端到端测试 | Playwright              | 1.66    |

## 快速启动

### 前置条件

- Node.js `^20.19.0 || >=22.12.0`（Vite 8 的最低要求）

### 安装依赖

```bash
cd frontend
npm install
```

### 启动开发服务器

```bash
npm run dev
```

默认运行在 `http://localhost:5173`，API 请求通过 Vite 代理转发到后端。
代理目标按以下优先级解析：Aspire 服务发现环境变量 → `API_HTTP` / `API_HTTPS` →
`VITE_API_TARGET` → `http://localhost:12580`。

### 类型检查与生产构建

```bash
npm run typecheck   # 仅 vue-tsc 类型检查
npm run build       # 类型检查 + 生产构建
```

## 端到端测试

前端通过 Playwright 做端到端验证。`/api/**` 请求由 `e2e/support/mockApi.ts`
的内存态模拟层应答，**不依赖 PostgreSQL / Redis / RabbitMQ / S3 等外部基础设施**，
可在 CI 中无容器运行。

```bash
npx playwright install chromium   # 首次需要安装浏览器

npm run test:e2e          # 运行全部用例
npm run test:e2e:ui       # 交互式调试
npm run test:e2e:report   # 查看 HTML 报告
```

### 测试架构

| 文件                        | 职责                                                             |
| --------------------------- | ---------------------------------------------------------------- |
| `e2e/support/mockApi.ts`    | 内存态业务数据 + 请求路由，业务码与后端 `ApiCodes` 严格对齐      |
| `e2e/support/fixtures.ts`   | Playwright fixture：注入登录态、挂载 API 拦截器                  |
| `e2e/support/ui.ts`         | naive-ui 组件交互封装（弹窗、日期选择器、下拉选择器、消息提示）  |

登录用户依据请求头的 `Bearer` 令牌解析，与前端真实鉴权链路一致；
`state` fixture 暴露内存态数据，用例可直接断言副作用。

### 规格覆盖

| 规格文件                  | 覆盖范围                                             |
| ------------------------- | ---------------------------------------------------- |
| `e2e/auth.spec.ts`        | 登录、验证码、令牌失效跳转、登出吊销会话             |
| `e2e/books.spec.ts`       | 图书 CRUD、关键字搜索、ISBN 重复、分类管理           |
| `e2e/members.spec.ts`     | 读者 CRUD、停用启用、注销前置校验                    |
| `e2e/circulation.spec.ts` | 借阅、归还、续借上限、预约、罚款支付与豁免           |
| `e2e/admin.spec.ts`       | 通知、报表趋势、权限菜单过滤、角色管理               |

## 项目结构

```
frontend/
├── index.html
├── package.json
├── playwright.config.ts                    # Playwright 配置
├── vite.config.ts
├── tsconfig.json
├── e2e/                                    # 端到端测试
│   ├── support/
│   │   ├── mockApi.ts                      # 内存态 API 模拟层
│   │   ├── fixtures.ts                     # 测试 fixture
│   │   └── ui.ts                           # naive-ui 交互封装
│   ├── auth.spec.ts
│   ├── books.spec.ts
│   ├── members.spec.ts
│   ├── circulation.spec.ts
│   └── admin.spec.ts
└── src/
    ├── main.ts                             # 入口
    ├── App.vue                             # 根组件
    ├── router/
    │   └── index.ts                        # 路由配置 + 导航守卫 + 权限校验
    ├── stores/
    │   └── auth.ts                         # 认证状态管理 (Pinia)
    ├── utils/
    │   ├── api.ts                          # HTTP 请求封装 + 会话失效处理
    │   └── apiCodes.ts                     # 业务码常量 + 中文文案映射
    ├── composables/
    │   ├── usePermission.ts                # 前端权限判断
    │   └── useAvatarUrl.ts                 # 头像预签名 URL 自动续期
    ├── components/
    │   ├── CoverUpload.vue                 # 封面上传
    │   ├── DetailDrawer.vue                # 详情抽屉
    │   └── SelectorPopup.vue               # 通用选择器弹窗
    ├── layouts/
    │   └── MainLayout.vue                  # 主布局（侧边栏 + 顶栏）
    ├── views/
    │   ├── login/                          # 登录页
    │   ├── dashboard/                      # 工作台
    │   ├── books/                          # 图书管理 / 分类管理
    │   ├── members/                        # 读者管理
    │   ├── borrowing/                      # 借还管理
    │   ├── reservations/                   # 预约管理
    │   ├── fines/                          # 罚款管理
    │   ├── reports/                        # 统计报表
    │   ├── notifications/                  # 消息通知
    │   └── users/                          # 用户管理 / 角色管理
    └── styles/
        └── global.css                      # 全局样式
```

## 页面路由

| 路由             | 页面     | 说明                | 需要登录 | 需要权限             |
| ---------------- | -------- | ------------------- | -------- | -------------------- |
| `/login`         | 登录     | 管理员登录          | 否       | -                    |
| `/dashboard`     | 工作台   | 系统概览            | 是       | -                    |
| `/books`         | 图书管理 | 图书 CRUD           | 是       | `books.view`         |
| `/categories`    | 分类管理 | 多级分类树          | 是       | `categories.view`    |
| `/members`       | 读者管理 | 会员 CRUD           | 是       | `members.view`       |
| `/borrowing`     | 借还管理 | 借阅/归还/续借/丢失 | 是       | `borrowing.view`     |
| `/reservations`  | 预约管理 | 预约/取消           | 是       | `reservation.view`   |
| `/fines`         | 罚款管理 | 罚款/缴纳/豁免      | 是       | `fines.view`         |
| `/reports`       | 统计报表 | 数据统计            | 是       | `reports.view`       |
| `/notifications` | 消息通知 | 通知列表            | 是       | `notifications.view` |
| `/users`         | 用户管理 | 管理员 CRUD         | 是       | `users.view`         |
| `/roles`         | 角色管理 | 角色+权限           | 是       | `roles.view`         |

## 认证机制

- **路由守卫**：所有需要认证的页面在 `router.beforeEach` 中校验登录状态，未登录自动跳转 `/login`
- **权限校验**：路由 `meta.permission` 定义所需权限码，守卫中调用 `usePermission` 校验，
  无权限时回退 `/dashboard`；侧边栏菜单按权限过滤
- **会话失效处理**：后端统一响应契约将 401 归一化为 **HTTP 200 + `code: 401`**，
  因此 `api.ts` 按**业务码**（`ApiCodes.Common.Unauthorized` / `ApiCodes.Auth.InvalidToken`）
  判断登录态失效，而非 HTTP 状态码；命中后清理本地状态并跳转登录页
- **登出**：先调用 `POST /api/auth/logout` 让后端吊销 Redis 会话，再清理本地登录态
- **Token 存储**：JWT 存储在 `localStorage`，每次请求通过 `Authorization: Bearer` 头携带
- **默认进入**：访问根路径 `/` 自动重定向到 `/dashboard`；已登录用户访问 `/login` 自动重定向到 `/dashboard`

## 业务码与错误提示

后端业务失败统一返回 HTTP 200 + 业务码，`msg` 为英文技术描述。
`src/utils/apiCodes.ts` 维护与后端 `ApiCodes` 一致的常量及中文文案映射，
所有视图通过 `resolveCodeMessage(code, msg)` 生成用户可读提示，未命中时回退到后端原始 `msg`。

## 两类"用户"的区别

| 类型          | 对应页面              | 能否登录系统 | 说明                                   |
| ------------- | --------------------- | ------------ | -------------------------------------- |
| **后台用户**  | `系统管理 → 用户管理` | ✅ 能         | 图书馆工作人员，登录后台进行日常操作   |
| **读者/会员** | `读者管理`            | ❌ 不能       | 图书馆的借书人，由管理员代办借还等操作 |

当前系统是**后台管理系统**，仅供图书馆工作人员使用。读者没有自助门户，所有借书、还书、预约、罚款等操作均由管理员在后台代为办理。

## 默认账号

系统首次启动时会自动种子以下后台登录账号：

| 角色       | 用户名      | 密码             | 说明                          |
| ---------- | ----------- | ---------------- | ----------------------------- |
| 系统管理员 | `admin`     | `Admin@123456`   | 拥有全部权限                  |
| 图书管理员 | `librarian` | `Library@123456` | 图书/借阅/会员/罚款等管理权限 |

> 以上账号密码可在首次登录后通过「系统管理 → 用户管理」修改。

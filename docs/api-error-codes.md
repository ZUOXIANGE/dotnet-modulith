# API 错误码对照（对外）

本文档面向前端与外部调用方，约定 `DotNetModulith` 的统一响应与错误码语义。

## 响应格式

所有接口（成功/失败）均返回 `HTTP 200`，通过 `code` 区分业务结果。

```json
{
  "msg": "success",
  "code": 200,
  "data": {}
}
```

- `msg`：结果描述
- `code`：业务码（见下文）
- `data`：业务数据或错误详情

### 响应头 `X-Biz-Code`

每个统一响应都会在同名响应头中回写业务码，值与响应体的 `code` 严格一致：

```
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Biz-Code: 60502

{"msg":"罚款未缴清，无法结清","code":60502,"data":null}
```

用途：网关、边车、日志采集等中间层无需反序列化响应体即可按业务码做路由、重试或告警分级。
名称常量见 `ApiHeaderNames.BizCode`，注入点共三处（MVC 结果过滤器、异常处理中间件、
状态码归一化中间件），因此正常返回、`BusinessException`、框架层 404/405/401/403 都会带上该头。

注意：

- 该头只描述业务结果，**不参与** HTTP 状态码语义；HTTP 状态码仍恒为 200
- 若启用浏览器跨域（CORS），需在 `WithExposedHeaders` 中暴露 `X-Biz-Code` 才能被前端 JS 读取
- 文件下载类响应（如 `GET /api/storage/objects/{key}`）返回二进制流而非统一响应体，不带该头

> 框架层产生的状态码同样归一化：未匹配路由返回 `ApiCodes.Common.NotFound`，
> 方法不允许返回 `ApiCodes.Common.ValidationFailed`，未认证/无权限分别返回
> `ApiCodes.Common.Unauthorized` / `ApiCodes.Common.Forbidden`，HTTP 状态码一律为 200。
> 仅健康检查端点（`/health`、`/alive`、`/startup`、`/ready`）保留真实 HTTP 状态码。

## 编码规则

| 区间    | 归属                            |
| ------- | ------------------------------- |
| 2xx-5xx | 通用（与 HTTP 语义同构）        |
| 40xxx   | 认证域 `ApiCodes.Auth`          |
| 50xxx   | 用户与角色域 `ApiCodes.User`    |
| 601xx   | 图书域 `ApiCodes.Book`          |
| 602xx   | 会员域 `ApiCodes.Member`        |
| 603xx   | 借阅域 `ApiCodes.Borrowing`     |
| 604xx   | 预约域 `ApiCodes.Reservation`   |
| 605xx   | 罚款域 `ApiCodes.Fine`          |

## 通用错误码（ApiCodes.Common）

| code | 常量                               | 含义             | 建议处理                   |
| ---- | ---------------------------------- | ---------------- | -------------------------- |
| 200  | `ApiCodes.Common.Success`          | 成功             | 正常渲染数据               |
| 400  | `ApiCodes.Common.ValidationFailed` | 请求参数校验失败 | 提示用户修正输入           |
| 401  | `ApiCodes.Common.Unauthorized`     | 未登录或令牌失效 | 触发重新登录               |
| 403  | `ApiCodes.Common.Forbidden`        | 无权限访问       | 提示无权限并隐藏相关操作   |
| 404  | `ApiCodes.Common.NotFound`         | 资源不存在       | 提示“数据不存在”并允许重试 |
| 500  | `ApiCodes.Common.InternalError`    | 服务内部错误     | 提示稍后重试并上报日志     |

## 认证域错误码（ApiCodes.Auth）

| code  | 常量                               | 含义               | 触发场景                   |
| ----- | ---------------------------------- | ------------------ | -------------------------- |
| 40001 | `ApiCodes.Auth.InvalidCredentials` | 用户名或密码错误   | 登录失败                   |
| 40002 | `ApiCodes.Auth.InvalidToken`       | 令牌无效或已失效   | 登出后令牌继续访问、黑名单 |
| 40003 | `ApiCodes.Auth.UserDisabled`       | 用户已被禁用       | 被停用账号继续尝试登录     |
| 40004 | `ApiCodes.Auth.CaptchaInvalid`     | 验证码无效或已过期 | 登录/注册验证码校验失败    |

## 用户与角色域错误码（ApiCodes.User）

| code  | 常量                                  | 含义         | 触发场景                   |
| ----- | ------------------------------------- | ------------ | -------------------------- |
| 50001 | `ApiCodes.User.UserNameAlreadyExists` | 用户名已存在 | 创建用户时用户名重复       |
| 50002 | `ApiCodes.User.EmailAlreadyExists`    | 邮箱已存在   | 创建用户时邮箱重复         |
| 50003 | `ApiCodes.User.RoleNotFound`          | 角色不存在   | 分配角色时角色标识无效     |
| 50004 | `ApiCodes.User.InvalidPermission`     | 权限编码无效 | 创建或更新角色权限时非法   |
| 50005 | `ApiCodes.User.RoleNameAlreadyExists` | 角色名已存在 | 创建角色时名称重复         |
| 50006 | `ApiCodes.User.InvalidCurrentPassword` | 当前密码错误 | 用户修改本人密码时校验失败 |

## 图书域错误码（ApiCodes.Book）

| code  | 常量                              | 含义               | 触发场景                     |
| ----- | --------------------------------- | ------------------ | ---------------------------- |
| 60101 | `ApiCodes.Book.NotFound`          | 图书不存在         | 借阅/更新/删除时图书标识无效 |
| 60102 | `ApiCodes.Book.CategoryNotFound`  | 分类不存在         | 创建或更新图书时分类无效     |
| 60103 | `ApiCodes.Book.IsbnAlreadyExists` | ISBN 已存在        | 创建或更新图书时 ISBN 重复   |
| 60104 | `ApiCodes.Book.NoAvailableCopies` | 没有可借阅的复本   | 可借复本为 0 时仍发起借阅    |
| 60105 | `ApiCodes.Book.AllCopiesReturned` | 所有复本均已归还   | 归还数量超过馆藏总量         |

## 会员域错误码（ApiCodes.Member）

| code  | 常量                                       | 含义                     | 触发场景                     |
| ----- | ------------------------------------------ | ------------------------ | ---------------------------- |
| 60201 | `ApiCodes.Member.NotFound`                 | 会员不存在               | 借阅/预约/罚款时会员标识无效 |
| 60202 | `ApiCodes.Member.PhoneAlreadyExists`       | 手机号已存在             | 创建或更新会员时手机号重复   |
| 60203 | `ApiCodes.Member.InvalidMembershipType`    | 会员类型不合法           | 会员类型枚举解析失败         |
| 60204 | `ApiCodes.Member.NotActive`                | 会员状态不是激活态       | 停用/过期会员发起借阅或预约  |
| 60205 | `ApiCodes.Member.BorrowLimitReached`       | 已达到最大借阅数量       | 在借数量已达会员等级上限     |
| 60206 | `ApiCodes.Member.NoBorrowedBooks`          | 当前没有在借图书         | 在借数量为 0 时执行归还扣减  |
| 60207 | `ApiCodes.Member.CannotSuspendCancelled`   | 已注销会员不能停用       | 对已注销会员调用停用         |
| 60208 | `ApiCodes.Member.CannotCancelWithBorrowedBooks` | 仍有在借图书，不能注销 | 在借数量大于 0 时注销会员    |

## 借阅域错误码（ApiCodes.Borrowing）

| code  | 常量                                        | 含义                           | 触发场景                       |
| ----- | ------------------------------------------- | ------------------------------ | ------------------------------ |
| 60301 | `ApiCodes.Borrowing.NotFound`               | 借阅记录不存在                 | 归还/续借/标记遗失时标识无效   |
| 60302 | `ApiCodes.Borrowing.InvalidStatusForReturn` | 当前状态不允许归还             | 已归还或已遗失的记录再次归还   |
| 60303 | `ApiCodes.Borrowing.InvalidStatusForRenew`  | 当前状态不允许续借             | 已归还或已遗失的记录发起续借   |
| 60304 | `ApiCodes.Borrowing.MaxRenewalReached`      | 已达到最大续借次数             | 续借次数达到 `MaxRenewalCount` |
| 60305 | `ApiCodes.Borrowing.InvalidStatusForMarkLost` | 当前状态不允许标记遗失       | 已归还的记录标记遗失           |
| 60306 | `ApiCodes.Borrowing.AlreadyBorrowedSameBook` | 该会员已借阅同一本图书且未归还 | 同一会员重复借阅同一本图书     |

## 预约域错误码（ApiCodes.Reservation）

| code  | 常量                                            | 含义                           | 触发场景                       |
| ----- | ----------------------------------------------- | ------------------------------ | ------------------------------ |
| 60401 | `ApiCodes.Reservation.NotFound`                 | 预约记录不存在                 | 查询或取消时标识无效           |
| 60402 | `ApiCodes.Reservation.InvalidStatusForFulfill`  | 当前状态不允许满足预约         | 非待处理预约执行满足           |
| 60403 | `ApiCodes.Reservation.InvalidStatusForCancel`   | 当前状态不允许取消预约         | 已满足/已取消/已过期的预约取消 |
| 60404 | `ApiCodes.Reservation.DuplicatePendingReservation` | 该会员对同一本图书已有待处理预约 | 重复提交预约               |
| 60405 | `ApiCodes.Reservation.NoPendingReservation`     | 该图书没有待处理预约           | 对无排队记录的图书执行满足     |

## 罚款域错误码（ApiCodes.Fine）

| code  | 常量                                   | 含义                 | 触发场景                 |
| ----- | -------------------------------------- | -------------------- | ------------------------ |
| 60501 | `ApiCodes.Fine.NotFound`               | 罚款记录不存在       | 支付/减免时标识无效      |
| 60502 | `ApiCodes.Fine.InvalidStatusForPay`    | 当前状态不允许支付   | 已支付或已减免的罚款支付 |
| 60503 | `ApiCodes.Fine.InvalidStatusForWaive`  | 当前状态不允许减免   | 已支付或已减免的罚款减免 |
| 60504 | `ApiCodes.Fine.InvalidAmount`          | 罚款金额必须大于零   | 创建罚款时金额小于等于 0 |
| 60505 | `ApiCodes.Fine.InvalidReason`          | 罚款原因不合法       | 罚款原因枚举解析失败     |

## 兼容性约定

- 现有 `code` 不做语义变更。
- 新增错误码只增不减，避免破坏客户端兼容性。
- 推荐客户端按“`code` + `msg`”双维度处理，避免仅依赖文案。
- 领域层状态机守卫统一抛出 `BusinessException`，不再出现被映射为 `ApiCodes.Common.InternalError` 的业务失败。

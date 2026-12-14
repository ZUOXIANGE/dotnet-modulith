/**
 * 后端业务码常量，与 DotNetModulith.Abstractions.Results.ApiCodes 保持一致
 * 统一响应契约：所有接口 HTTP 200，由 code 区分业务结果
 */
export const ApiCodes = {
  Common: {
    Success: 200,
    ValidationFailed: 400,
    Unauthorized: 401,
    Forbidden: 403,
    NotFound: 404,
    InternalError: 500
  },
  Auth: {
    InvalidCredentials: 40001,
    InvalidToken: 40002,
    UserDisabled: 40003,
    CaptchaInvalid: 40004
  },
  User: {
    UserNameAlreadyExists: 50001,
    EmailAlreadyExists: 50002,
    RoleNotFound: 50003,
    InvalidPermission: 50004,
    RoleNameAlreadyExists: 50005,
    InvalidCurrentPassword: 50006
  },
  Book: {
    NotFound: 60101,
    CategoryNotFound: 60102,
    IsbnAlreadyExists: 60103,
    NoAvailableCopies: 60104,
    AllCopiesReturned: 60105
  },
  Member: {
    NotFound: 60201,
    PhoneAlreadyExists: 60202,
    InvalidMembershipType: 60203,
    NotActive: 60204,
    BorrowLimitReached: 60205,
    NoBorrowedBooks: 60206,
    CannotSuspendCancelled: 60207,
    CannotCancelWithBorrowedBooks: 60208
  },
  Borrowing: {
    NotFound: 60301,
    InvalidStatusForReturn: 60302,
    InvalidStatusForRenew: 60303,
    MaxRenewalReached: 60304,
    InvalidStatusForMarkLost: 60305,
    AlreadyBorrowedSameBook: 60306
  },
  Reservation: {
    NotFound: 60401,
    InvalidStatusForFulfill: 60402,
    InvalidStatusForCancel: 60403,
    DuplicatePendingReservation: 60404,
    NoPendingReservation: 60405
  },
  Fine: {
    NotFound: 60501,
    InvalidStatusForPay: 60502,
    InvalidStatusForWaive: 60503,
    InvalidAmount: 60504,
    InvalidReason: 60505
  }
} as const

/** 触发重新登录的业务码：令牌失效或被强制登出 */
export const SESSION_EXPIRED_CODES: readonly number[] = [
  ApiCodes.Common.Unauthorized,
  ApiCodes.Auth.InvalidToken
]

/**
 * 业务码到用户可读文案的映射
 * 后端 msg 为英文技术描述，此处覆盖为中文业务提示；未命中时回退到后端 msg
 */
const CODE_MESSAGES: Record<number, string> = {
  [ApiCodes.Common.ValidationFailed]: '请求参数有误，请检查后重试',
  [ApiCodes.Common.Unauthorized]: '登录已失效，请重新登录',
  [ApiCodes.Common.Forbidden]: '没有该操作的权限',
  [ApiCodes.Common.NotFound]: '请求的资源不存在',
  [ApiCodes.Common.InternalError]: '服务器内部错误，请稍后重试',

  [ApiCodes.Auth.InvalidCredentials]: '用户名或密码错误',
  [ApiCodes.Auth.InvalidToken]: '登录已失效，请重新登录',
  [ApiCodes.Auth.UserDisabled]: '账号已被禁用，请联系管理员',
  [ApiCodes.Auth.CaptchaInvalid]: '验证码无效或已过期',

  [ApiCodes.User.UserNameAlreadyExists]: '用户名已存在',
  [ApiCodes.User.EmailAlreadyExists]: '邮箱已被使用',
  [ApiCodes.User.RoleNotFound]: '所选角色不存在',
  [ApiCodes.User.InvalidPermission]: '包含不合法的权限编码',
  [ApiCodes.User.RoleNameAlreadyExists]: '角色名已存在',
  [ApiCodes.User.InvalidCurrentPassword]: '当前密码不正确',

  [ApiCodes.Book.NotFound]: '图书不存在',
  [ApiCodes.Book.CategoryNotFound]: '分类不存在',
  [ApiCodes.Book.IsbnAlreadyExists]: 'ISBN 已存在',
  [ApiCodes.Book.NoAvailableCopies]: '没有可借的复本',
  [ApiCodes.Book.AllCopiesReturned]: '所有复本均已归还',

  [ApiCodes.Member.NotFound]: '读者不存在',
  [ApiCodes.Member.PhoneAlreadyExists]: '手机号已被使用',
  [ApiCodes.Member.InvalidMembershipType]: '会员类型不合法',
  [ApiCodes.Member.NotActive]: '读者状态不可用，无法办理该业务',
  [ApiCodes.Member.BorrowLimitReached]: '读者已达到借阅上限',
  [ApiCodes.Member.NoBorrowedBooks]: '读者没有未归还的图书',
  [ApiCodes.Member.CannotSuspendCancelled]: '已注销的读者无法停用',
  [ApiCodes.Member.CannotCancelWithBorrowedBooks]: '读者仍有未归还图书，无法注销',

  [ApiCodes.Borrowing.NotFound]: '借阅记录不存在',
  [ApiCodes.Borrowing.InvalidStatusForReturn]: '当前状态不允许归还',
  [ApiCodes.Borrowing.InvalidStatusForRenew]: '当前状态不允许续借',
  [ApiCodes.Borrowing.MaxRenewalReached]: '已达到最大续借次数',
  [ApiCodes.Borrowing.InvalidStatusForMarkLost]: '当前状态不允许标记遗失',
  [ApiCodes.Borrowing.AlreadyBorrowedSameBook]: '该读者已借阅同一本图书且尚未归还',

  [ApiCodes.Reservation.NotFound]: '预约记录不存在',
  [ApiCodes.Reservation.InvalidStatusForFulfill]: '当前状态不允许履约',
  [ApiCodes.Reservation.InvalidStatusForCancel]: '当前状态不允许取消',
  [ApiCodes.Reservation.DuplicatePendingReservation]: '该读者已预约这本书且尚未处理',
  [ApiCodes.Reservation.NoPendingReservation]: '该图书没有待处理的预约',

  [ApiCodes.Fine.NotFound]: '罚款记录不存在',
  [ApiCodes.Fine.InvalidStatusForPay]: '当前状态不允许支付',
  [ApiCodes.Fine.InvalidStatusForWaive]: '当前状态不允许豁免',
  [ApiCodes.Fine.InvalidAmount]: '罚款金额必须大于 0',
  [ApiCodes.Fine.InvalidReason]: '罚款类型不合法'
}

/**
 * 解析业务码对应的中文提示
 * @param code 业务码
 * @param fallbackMsg 后端返回的原始消息
 */
export function resolveCodeMessage(code: number, fallbackMsg?: string): string {
  return CODE_MESSAGES[code] ?? fallbackMsg ?? `操作失败（${code}）`
}

/** 业务失败错误，携带业务码与后端原始消息 */
export class ApiError extends Error {
  readonly code: number
  readonly serverMessage: string

  constructor(code: number, serverMessage: string) {
    super(resolveCodeMessage(code, serverMessage))
    this.name = 'ApiError'
    this.code = code
    this.serverMessage = serverMessage
  }

  /** 是否为登录态失效，需要重新登录 */
  get isSessionExpired(): boolean {
    return SESSION_EXPIRED_CODES.includes(this.code)
  }
}

/**
 * 将捕获到的异常转换为用户可读文案
 * @param error 捕获到的异常
 * @param fallback 非业务异常时的兜底文案
 */
export function toErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  if (error instanceof Error && error.message) {
    return error.message
  }
  return fallback
}

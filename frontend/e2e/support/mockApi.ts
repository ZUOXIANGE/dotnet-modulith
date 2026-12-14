/**
 * 端到端测试用的内存态 API 模拟层
 * 通过 page.route 拦截 /api/**，为前端提供确定性的业务数据，
 * 使 E2E 不依赖 PostgreSQL / Redis / RabbitMQ / S3 等外部基础设施
 */

export interface ApiEnvelope<T> {
  code: number
  msg: string
  data: T
}

export const ApiCodes = {
  Success: 200,
  ValidationFailed: 400,
  Unauthorized: 401,
  Forbidden: 403,
  NotFound: 404,
  InternalError: 500,
  Auth: {
    InvalidCredentials: 40001,
    InvalidToken: 40002,
    UserDisabled: 40003,
    CaptchaInvalid: 40004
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

export const ADMIN_USER = {
  id: '00000000-0000-0000-0000-000000000001',
  userName: 'admin',
  displayName: '系统管理员',
  email: 'admin@library.local',
  avatarUrl: '',
  roles: ['admin'],
  permissions: [
    'books.view', 'books.create',
    'categories.view', 'categories.create',
    'members.view', 'members.create',
    'borrowing.view', 'borrowing.borrow',
    'reservation.view', 'reservation.create',
    'fines.view', 'fines.create',
    'reports.view',
    'notifications.view',
    'users.view', 'users.create',
    'roles.view', 'roles.create', 'roles.edit'
  ]
}

export const READONLY_USER = {
  id: '00000000-0000-0000-0000-000000000002',
  userName: 'viewer',
  displayName: '只读访客',
  email: 'viewer@library.local',
  avatarUrl: '',
  roles: ['viewer'],
  permissions: ['books.view', 'reports.view']
}

export const CREDENTIALS = {
  admin: { userName: 'admin', password: 'Admin@123456' },
  viewer: { userName: 'viewer', password: 'Viewer@123456' }
}

export const VALID_CAPTCHA_CODE = 'ABCD'

interface Category {
  id: string
  name: string
  description: string
  parentId: string | null
  parentName: string | null
  sortOrder: number
  createdAt: string
}

interface Book {
  id: string
  isbn: string
  title: string
  author: string
  publisher: string
  publishDate: string
  categoryId: string
  categoryName: string
  totalCopies: number
  availableCopies: number
  coverImageUrl: string
  status: string
  description: string
  createdAt: string
  updatedAt: string
}

interface Member {
  id: string
  name: string
  phone: string
  email: string
  address: string
  membershipType: string
  status: string
  maxBorrowCount: number
  currentBorrowCount: number
  joinDate: string
  expiryDate: string | null
  createdAt: string
  updatedAt: string
}

interface Borrowing {
  id: string
  bookId: string
  bookTitle: string
  memberId: string
  memberName: string
  borrowDate: string
  dueDate: string
  returnDate: string | null
  status: string
  renewalCount: number
  notes: string | null
  createdAt: string
  updatedAt: string
}

interface Reservation {
  id: string
  bookId: string
  bookTitle: string
  memberId: string
  memberName: string
  reserveDate: string
  expiryDate: string
  status: string
  queuePosition: number
  createdAt: string
  updatedAt: string
}

interface Fine {
  id: string
  memberId: string
  memberName: string
  borrowingRecordId: string | null
  amount: number
  reason: string
  status: string
  createdAt: string
  paidAt: string | null
  updatedAt: string
}

interface Notification {
  id: string
  title: string
  content: string
  type: string
  recipientId: string
  isRead: boolean
  createdAt: string
  readAt: string | null
}

interface User {
  id: string
  userName: string
  displayName: string
  email: string
  isActive: boolean
  createdAt: string
  lastLoginAt: string | null
  roles: string[]
}

interface Role {
  id: string
  name: string
  description: string | null
  isSystem: boolean
  permissions: string[]
}

const now = '2026-01-15T08:00:00Z'
const today = '2026-01-15'

function uid(prefix: string): string {
  return `${prefix}-${Math.random().toString(36).slice(2, 10)}`
}

export interface MockState {
  categories: Category[]
  books: Book[]
  members: Member[]
  borrowings: Borrowing[]
  reservations: Reservation[]
  fines: Fine[]
  notifications: Notification[]
  users: User[]
  roles: Role[]
  permissions: { code: string; name: string; group: string; description: string }[]
  maxRenewalCount: number
  renewalDays: number
  /** 为 true 时所有需鉴权接口返回 401，用于验证会话失效处理 */
  sessionExpired: boolean
  /** 记录收到的请求，用于断言前端是否调用了指定接口 */
  requests: { method: string; path: string; body: unknown }[]
}

export function createInitialState(): MockState {
  const literatureId = 'cat-literature'
  const techId = 'cat-tech'

  return {
    categories: [
      { id: literatureId, name: '文学', description: '文学类图书', parentId: null, parentName: null, sortOrder: 1, createdAt: now },
      { id: techId, name: '计算机', description: '计算机类图书', parentId: null, parentName: null, sortOrder: 2, createdAt: now }
    ],
    books: [
      {
        id: 'book-1',
        isbn: '978-7-111-11111-1',
        title: '深入理解计算机系统',
        author: '兰德尔·布莱恩特',
        publisher: '机械工业出版社',
        publishDate: '2016-11-01',
        categoryId: techId,
        categoryName: '计算机',
        totalCopies: 3,
        availableCopies: 2,
        coverImageUrl: '',
        status: 'Available',
        description: '计算机系统经典教材',
        createdAt: now,
        updatedAt: now
      },
      {
        id: 'book-2',
        isbn: '978-7-020-22222-2',
        title: '百年孤独',
        author: '加西亚·马尔克斯',
        publisher: '人民文学出版社',
        publishDate: '2011-06-01',
        categoryId: literatureId,
        categoryName: '文学',
        totalCopies: 1,
        availableCopies: 0,
        coverImageUrl: '',
        status: 'Unavailable',
        description: '魔幻现实主义代表作',
        createdAt: now,
        updatedAt: now
      }
    ],
    members: [
      {
        id: 'member-1',
        name: '张三',
        phone: '13800000001',
        email: 'zhangsan@example.com',
        address: '宜宾市翠屏区',
        membershipType: 'Normal',
        status: 'Active',
        maxBorrowCount: 5,
        currentBorrowCount: 1,
        joinDate: '2025-01-01',
        expiryDate: '2027-01-01',
        createdAt: now,
        updatedAt: now
      },
      {
        id: 'member-2',
        name: '李四',
        phone: '13800000002',
        email: 'lisi@example.com',
        address: '宜宾市南岸',
        membershipType: 'Student',
        status: 'Suspended',
        maxBorrowCount: 3,
        currentBorrowCount: 0,
        joinDate: '2025-03-01',
        expiryDate: '2027-03-01',
        createdAt: now,
        updatedAt: now
      }
    ],
    borrowings: [
      {
        id: 'borrowing-1',
        bookId: 'book-1',
        bookTitle: '深入理解计算机系统',
        memberId: 'member-1',
        memberName: '张三',
        borrowDate: '2026-01-05',
        dueDate: '2026-02-04',
        returnDate: null,
        status: 'Borrowed',
        renewalCount: 0,
        notes: null,
        createdAt: now,
        updatedAt: now
      }
    ],
    reservations: [
      {
        id: 'reservation-1',
        bookId: 'book-2',
        bookTitle: '百年孤独',
        memberId: 'member-1',
        memberName: '张三',
        reserveDate: '2026-01-10',
        expiryDate: '2026-01-17',
        status: 'Pending',
        queuePosition: 1,
        createdAt: now,
        updatedAt: now
      }
    ],
    fines: [
      {
        id: 'fine-1',
        memberId: 'member-1',
        memberName: '张三',
        borrowingRecordId: 'borrowing-1',
        amount: 15,
        reason: 'Overdue',
        status: 'Unpaid',
        createdAt: now,
        paidAt: null,
        updatedAt: now
      }
    ],
    notifications: [
      {
        id: 'notification-1',
        title: '借阅成功',
        content: '您已成功借阅《深入理解计算机系统》',
        type: 'BorrowDue',
        recipientId: 'member-1',
        isRead: false,
        createdAt: now,
        readAt: null
      },
      {
        id: 'notification-2',
        title: '图书逾期提醒',
        content: '您借阅的《百年孤独》已逾期 3 天',
        type: 'Overdue',
        recipientId: 'member-1',
        isRead: true,
        createdAt: now,
        readAt: now
      }
    ],
    users: [
      {
        id: ADMIN_USER.id,
        userName: 'admin',
        displayName: '系统管理员',
        email: 'admin@library.local',
        isActive: true,
        createdAt: now,
        lastLoginAt: now,
        roles: ['admin']
      },
      {
        id: READONLY_USER.id,
        userName: 'viewer',
        displayName: '只读访客',
        email: 'viewer@library.local',
        isActive: true,
        createdAt: now,
        lastLoginAt: null,
        roles: ['viewer']
      }
    ],
    roles: [
      { id: 'role-admin', name: 'admin', description: '系统管理员', isSystem: true, permissions: [...ADMIN_USER.permissions] },
      { id: 'role-viewer', name: 'viewer', description: '只读访客', isSystem: false, permissions: [...READONLY_USER.permissions] }
    ],
    permissions: [
      { code: 'books.view', name: '查看图书', group: '图书管理', description: '查看图书列表与详情' },
      { code: 'books.create', name: '维护图书', group: '图书管理', description: '新增、编辑、删除图书' },
      { code: 'categories.view', name: '查看分类', group: '图书管理', description: '查看分类列表' },
      { code: 'categories.create', name: '维护分类', group: '图书管理', description: '新增、编辑、删除分类' },
      { code: 'members.view', name: '查看读者', group: '读者管理', description: '查看读者列表与详情' },
      { code: 'members.create', name: '维护读者', group: '读者管理', description: '新增、编辑、停用、注销读者' },
      { code: 'borrowing.view', name: '查看借还', group: '借还管理', description: '查看借阅记录' },
      { code: 'borrowing.borrow', name: '办理借还', group: '借还管理', description: '借阅、归还、续借、标记遗失' },
      { code: 'reservation.view', name: '查看预约', group: '借还管理', description: '查看预约记录' },
      { code: 'reservation.create', name: '办理预约', group: '借还管理', description: '新建、取消、履约预约' },
      { code: 'fines.view', name: '查看罚款', group: '罚款管理', description: '查看罚款记录' },
      { code: 'fines.create', name: '办理罚款', group: '罚款管理', description: '创建、支付、豁免罚款' },
      { code: 'reports.view', name: '查看报表', group: '统计报表', description: '查看统计报表' },
      { code: 'notifications.view', name: '查看通知', group: '消息通知', description: '查看消息通知' },
      { code: 'users.view', name: '查看用户', group: '系统管理', description: '查看用户列表' },
      { code: 'users.create', name: '维护用户', group: '系统管理', description: '新增、编辑、禁用用户' },
      { code: 'roles.view', name: '查看角色', group: '系统管理', description: '查看角色列表' },
      { code: 'roles.create', name: '新增角色', group: '系统管理', description: '新增角色' },
      { code: 'roles.edit', name: '编辑角色', group: '系统管理', description: '编辑角色与权限' }
    ],
    maxRenewalCount: 3,
    renewalDays: 30,
    sessionExpired: false,
    requests: []
  }
}

function ok<T>(data: T): ApiEnvelope<T> {
  return { code: ApiCodes.Success, msg: 'ok', data }
}

function fail(code: number, msg: string): ApiEnvelope<null> {
  return { code, msg, data: null }
}

function paginate<T>(items: T[], page: number, pageSize: number) {
  const start = (page - 1) * pageSize
  return { items: items.slice(start, start + pageSize), total: items.length, page, pageSize }
}

function matchKeyword(keyword: string | null, ...fields: (string | null | undefined)[]): boolean {
  if (!keyword) return true
  const kw = keyword.trim().toLowerCase()
  return fields.some(f => (f ?? '').toLowerCase().includes(kw))
}

function addDays(date: string, days: number): string {
  const d = new Date(`${date}T00:00:00Z`)
  d.setUTCDate(d.getUTCDate() + days)
  return d.toISOString().slice(0, 10)
}

/**
 * 解析请求并返回模拟响应
 * @param state 内存态数据
 * @param method HTTP 方法
 * @param url 完整 URL
 * @param body 已解析的请求体
 * @param authUser 当前登录用户（未登录为 null）
 */
export function resolveRequest(
  state: MockState,
  method: string,
  url: URL,
  body: any,
  authUser: typeof ADMIN_USER | null
): ApiEnvelope<unknown> {
  const path = url.pathname.replace(/^\/api/, '')
  const q = url.searchParams
  const page = Number(q.get('page') ?? 1)
  const pageSize = Number(q.get('pageSize') ?? 20)

  state.requests.push({ method, path, body })

  // 匿名可访问接口
  if (path === '/auth/captcha' && method === 'GET') {
    return ok({ captchaId: 'captcha-fixed', svgContent: '<svg xmlns="http://www.w3.org/2000/svg" width="120" height="34"></svg>' })
  }

  if (path === '/auth/login' && method === 'POST') {
    const { userName, password, captchaCode } = body ?? {}
    if (captchaCode !== VALID_CAPTCHA_CODE) {
      return fail(ApiCodes.Auth.CaptchaInvalid, 'captcha invalid or expired')
    }
    const cred = Object.values(CREDENTIALS).find(c => c.userName === userName && c.password === password)
    if (!cred) {
      return fail(ApiCodes.Auth.InvalidCredentials, 'invalid username or password')
    }
    const user = userName === 'admin' ? ADMIN_USER : READONLY_USER
    return ok({ accessToken: `token-${user.userName}`, user })
  }

  // 其余接口需要登录态
  if (!authUser) {
    return fail(ApiCodes.Common.Unauthorized, 'unauthorized')
  }

  if (state.sessionExpired) {
    return fail(ApiCodes.Auth.InvalidToken, 'invalid token')
  }

  const can = (perm: string) => authUser.permissions.includes(perm)

  // ---- 认证 ----
  if (path === '/auth/me' && method === 'GET') return ok(authUser)
  if (path === '/auth/logout' && method === 'POST') return ok(null)
  if (path === '/auth/avatar-access-url' && method === 'GET') {
    return ok({ avatarAccessUrl: '', expiresAtUtc: '2099-01-01T00:00:00Z' })
  }
  if (path === '/auth/change-password' && method === 'POST') {
    return body?.currentPassword === 'Admin@123456'
      ? ok(null)
      : fail(50006, 'current password is incorrect')
  }
  if (path === '/auth/avatar' && method === 'PUT') return ok(authUser)

  // ---- 图书 ----
  if (path === '/books' && method === 'GET') {
    const keyword = q.get('keyword')
    const categoryId = q.get('categoryId')
    const items = state.books.filter(b =>
      matchKeyword(keyword, b.title, b.isbn, b.author) &&
      (!categoryId || b.categoryId === categoryId))
    return ok(paginate(items, page, pageSize))
  }

  if (path === '/books' && method === 'POST') {
    if (!can('books.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    if (state.books.some(b => b.isbn === body.isbn)) {
      return fail(ApiCodes.Book.IsbnAlreadyExists, 'ISBN already exists')
    }
    const category = state.categories.find(c => c.id === body.categoryId)
    if (!category) return fail(ApiCodes.Book.CategoryNotFound, 'category not found')
    const book: Book = {
      id: uid('book'),
      isbn: body.isbn,
      title: body.title,
      author: body.author,
      publisher: body.publisher,
      publishDate: body.publishDate,
      categoryId: category.id,
      categoryName: category.name,
      totalCopies: body.totalCopies,
      availableCopies: body.totalCopies,
      coverImageUrl: '',
      status: 'Available',
      description: body.description ?? '',
      createdAt: now,
      updatedAt: now
    }
    state.books.push(book)
    return ok(book)
  }

  const bookMatch = path.match(/^\/books\/([^/]+)$/)
  if (bookMatch) {
    const book = state.books.find(b => b.id === bookMatch[1])
    if (!book) return fail(ApiCodes.Book.NotFound, 'book not found')
    if (method === 'GET') return ok(book)
    if (method === 'PUT') {
      if (!can('books.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      if (state.books.some(b => b.isbn === body.isbn && b.id !== book.id)) {
        return fail(ApiCodes.Book.IsbnAlreadyExists, 'ISBN already exists')
      }
      const category = state.categories.find(c => c.id === body.categoryId)
      if (!category) return fail(ApiCodes.Book.CategoryNotFound, 'category not found')
      const delta = body.totalCopies - book.totalCopies
      Object.assign(book, {
        isbn: body.isbn,
        title: body.title,
        author: body.author,
        publisher: body.publisher,
        publishDate: body.publishDate,
        categoryId: category.id,
        categoryName: category.name,
        totalCopies: body.totalCopies,
        availableCopies: Math.max(0, book.availableCopies + delta),
        description: body.description ?? '',
        updatedAt: now
      })
      return ok(book)
    }
    if (method === 'DELETE') {
      if (!can('books.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      state.books = state.books.filter(b => b.id !== book.id)
      return ok(null)
    }
  }

  // ---- 分类 ----
  if (path === '/categories' && method === 'GET') {
    return ok(state.categories.map(c => ({ ...c })))
  }
  if (path === '/categories' && method === 'POST') {
    if (!can('categories.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    if (state.categories.some(c => c.name === body.name)) {
      return fail(50005, 'category name already exists')
    }
    const parent = state.categories.find(c => c.id === body.parentId)
    const category: Category = {
      id: uid('cat'),
      name: body.name,
      description: body.description ?? '',
      parentId: parent?.id ?? null,
      parentName: parent?.name ?? null,
      sortOrder: body.sortOrder ?? 0,
      createdAt: now
    }
    state.categories.push(category)
    return ok(category)
  }
  const catMatch = path.match(/^\/categories\/([^/]+)$/)
  if (catMatch) {
    const category = state.categories.find(c => c.id === catMatch[1])
    if (!category) return fail(ApiCodes.Book.CategoryNotFound, 'category not found')
    if (method === 'PUT') {
      if (!can('categories.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      const parent = state.categories.find(c => c.id === body.parentId)
      Object.assign(category, {
        name: body.name,
        description: body.description ?? '',
        parentId: parent?.id ?? null,
        parentName: parent?.name ?? null,
        sortOrder: body.sortOrder ?? 0
      })
      return ok(category)
    }
    if (method === 'DELETE') {
      if (!can('categories.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      state.categories = state.categories.filter(c => c.id !== category.id)
      return ok(null)
    }
  }

  // ---- 读者 ----
  if (path === '/members' && method === 'GET') {
    const keyword = q.get('keyword')
    const status = q.get('status')
    const items = state.members.filter(m =>
      matchKeyword(keyword, m.name, m.phone, m.email) &&
      (!status || m.status === status))
    return ok(paginate(items, page, pageSize))
  }
  if (path === '/members' && method === 'POST') {
    if (!can('members.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    if (state.members.some(m => m.phone === body.phone)) {
      return fail(ApiCodes.Member.PhoneAlreadyExists, 'phone already exists')
    }
    const member: Member = {
      id: uid('member'),
      name: body.name,
      phone: body.phone,
      email: body.email,
      address: body.address ?? '',
      membershipType: body.membershipType,
      status: 'Active',
      maxBorrowCount: body.membershipType === 'Student' ? 3 : 5,
      currentBorrowCount: 0,
      joinDate: body.joinDate ?? today,
      expiryDate: body.expiryDate ?? null,
      createdAt: now,
      updatedAt: now
    }
    state.members.push(member)
    return ok(member)
  }
  const memberMatch = path.match(/^\/members\/([^/]+)$/)
  if (memberMatch) {
    const member = state.members.find(m => m.id === memberMatch[1])
    if (!member) return fail(ApiCodes.Member.NotFound, 'member not found')
    if (method === 'GET') return ok(member)
    if (method === 'PUT') {
      if (!can('members.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      if (state.members.some(m => m.phone === body.phone && m.id !== member.id)) {
        return fail(ApiCodes.Member.PhoneAlreadyExists, 'phone already exists')
      }
      Object.assign(member, {
        name: body.name,
        phone: body.phone,
        email: body.email,
        address: body.address ?? '',
        membershipType: body.membershipType,
        expiryDate: body.expiryDate ?? null,
        updatedAt: now
      })
      return ok(member)
    }
    if (method === 'DELETE') {
      if (!can('members.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      if (member.currentBorrowCount > 0) {
        return fail(ApiCodes.Member.CannotCancelWithBorrowedBooks, 'cannot cancel a member with borrowed books')
      }
      member.status = 'Cancelled'
      return ok(null)
    }
  }
  const memberAction = path.match(/^\/members\/([^/]+)\/(suspend|activate)$/)
  if (memberAction && method === 'POST') {
    const member = state.members.find(m => m.id === memberAction[1])
    if (!member) return fail(ApiCodes.Member.NotFound, 'member not found')
    if (memberAction[2] === 'suspend') {
      if (member.status === 'Cancelled') {
        return fail(ApiCodes.Member.CannotSuspendCancelled, 'cannot suspend a cancelled member')
      }
      member.status = 'Suspended'
    } else {
      member.status = 'Active'
    }
    return ok(member)
  }

  // ---- 借还 ----
  if (path === '/borrowings' && method === 'GET') {
    const keyword = q.get('keyword')
    const status = q.get('status')
    const items = state.borrowings.filter(b =>
      matchKeyword(keyword, b.bookTitle, b.memberName) &&
      (!status || b.status === status))
    return ok(paginate(items, page, pageSize))
  }
  if (path === '/borrowings/borrow' && method === 'POST') {
    if (!can('borrowing.borrow')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const book = state.books.find(b => b.id === body.bookId)
    if (!book) return fail(ApiCodes.Book.NotFound, 'book not found')
    const member = state.members.find(m => m.id === body.memberId)
    if (!member) return fail(ApiCodes.Member.NotFound, 'member not found')
    if (member.status !== 'Active') return fail(ApiCodes.Member.NotActive, 'member is not active')
    if (member.currentBorrowCount >= member.maxBorrowCount) {
      return fail(ApiCodes.Member.BorrowLimitReached, 'member has reached maximum borrow limit')
    }
    if (book.availableCopies <= 0) return fail(ApiCodes.Book.NoAvailableCopies, 'no available copies to borrow')
    if (state.borrowings.some(b => b.bookId === book.id && b.memberId === member.id && b.returnDate === null)) {
      return fail(ApiCodes.Borrowing.AlreadyBorrowedSameBook, 'member has already borrowed this book')
    }
    const borrowDays = Number(body.borrowDays ?? 30)
    const record: Borrowing = {
      id: uid('borrowing'),
      bookId: book.id,
      bookTitle: book.title,
      memberId: member.id,
      memberName: member.name,
      borrowDate: today,
      dueDate: addDays(today, borrowDays),
      returnDate: null,
      status: 'Borrowed',
      renewalCount: 0,
      notes: null,
      createdAt: now,
      updatedAt: now
    }
    state.borrowings.push(record)
    book.availableCopies -= 1
    member.currentBorrowCount += 1
    return ok(record)
  }
  const borrowingDetail = path.match(/^\/borrowings\/([^/]+)$/)
  if (borrowingDetail && method === 'GET') {
    const record = state.borrowings.find(b => b.id === borrowingDetail[1])
    return record ? ok(record) : fail(ApiCodes.Borrowing.NotFound, 'borrowing record not found')
  }
  const borrowingAction = path.match(/^\/borrowings\/([^/]+)\/(return|renew|lost)$/)
  if (borrowingAction && method === 'POST') {
    if (!can('borrowing.borrow')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const record = state.borrowings.find(b => b.id === borrowingAction[1])
    if (!record) return fail(ApiCodes.Borrowing.NotFound, 'borrowing record not found')
    const active = record.status === 'Borrowed' || record.status === 'Overdue'
    const action = borrowingAction[2]

    if (action === 'return') {
      if (!active) return fail(ApiCodes.Borrowing.InvalidStatusForReturn, 'only borrowed or overdue records can be returned')
      record.status = 'Returned'
      record.returnDate = today
      const book = state.books.find(b => b.id === record.bookId)
      if (book) book.availableCopies = Math.min(book.totalCopies, book.availableCopies + 1)
      const member = state.members.find(m => m.id === record.memberId)
      if (member) member.currentBorrowCount = Math.max(0, member.currentBorrowCount - 1)
    } else if (action === 'renew') {
      if (!active) return fail(ApiCodes.Borrowing.InvalidStatusForRenew, 'only borrowed or overdue records can be renewed')
      if (record.renewalCount >= state.maxRenewalCount) {
        return fail(ApiCodes.Borrowing.MaxRenewalReached, 'maximum renewal count reached')
      }
      record.renewalCount += 1
      record.dueDate = addDays(record.dueDate, state.renewalDays)
    } else {
      if (!active) return fail(ApiCodes.Borrowing.InvalidStatusForMarkLost, 'only borrowed or overdue records can be marked as lost')
      record.status = 'Lost'
      const member = state.members.find(m => m.id === record.memberId)
      if (member) member.currentBorrowCount = Math.max(0, member.currentBorrowCount - 1)
    }
    record.updatedAt = now
    return ok(record)
  }

  // ---- 预约 ----
  if (path === '/reservations' && method === 'GET') {
    const keyword = q.get('keyword')
    const status = q.get('status')
    const items = state.reservations.filter(r =>
      matchKeyword(keyword, r.bookTitle, r.memberName) &&
      (!status || r.status === status))
    return ok(paginate(items, page, pageSize))
  }
  if (path === '/reservations' && method === 'POST') {
    if (!can('reservation.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const book = state.books.find(b => b.id === body.bookId)
    if (!book) return fail(ApiCodes.Book.NotFound, 'book not found')
    const member = state.members.find(m => m.id === body.memberId)
    if (!member) return fail(ApiCodes.Member.NotFound, 'member not found')
    if (state.reservations.some(r => r.bookId === book.id && r.memberId === member.id && r.status === 'Pending')) {
      return fail(ApiCodes.Reservation.DuplicatePendingReservation, 'member already has a pending reservation for this book')
    }
    const queuePosition = state.reservations.filter(r => r.bookId === book.id && r.status === 'Pending').length + 1
    const reservation: Reservation = {
      id: uid('reservation'),
      bookId: book.id,
      bookTitle: book.title,
      memberId: member.id,
      memberName: member.name,
      reserveDate: today,
      expiryDate: addDays(today, 7),
      status: 'Pending',
      queuePosition,
      createdAt: now,
      updatedAt: now
    }
    state.reservations.push(reservation)
    return ok(reservation)
  }
  if (path === '/reservations/fulfill-next' && method === 'POST') {
    if (!can('reservation.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const next = state.reservations
      .filter(r => r.bookId === body.bookId && r.status === 'Pending')
      .sort((a, b) => a.queuePosition - b.queuePosition)[0]
    if (!next) return fail(ApiCodes.Reservation.NoPendingReservation, 'no pending reservation for this book')
    next.status = 'Fulfilled'
    next.updatedAt = now
    return ok(next)
  }
  const reservationDetail = path.match(/^\/reservations\/([^/]+)$/)
  if (reservationDetail) {
    const reservation = state.reservations.find(r => r.id === reservationDetail[1])
    if (!reservation) return fail(ApiCodes.Reservation.NotFound, 'reservation not found')
    if (method === 'GET') return ok(reservation)
    if (method === 'DELETE') {
      if (!can('reservation.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
      if (reservation.status !== 'Pending') {
        return fail(ApiCodes.Reservation.InvalidStatusForCancel, 'only pending reservations can be cancelled')
      }
      reservation.status = 'Cancelled'
      return ok(null)
    }
  }

  // ---- 罚款 ----
  if (path === '/fines' && method === 'GET') {
    const keyword = q.get('keyword')
    const status = q.get('status')
    const items = state.fines.filter(f =>
      matchKeyword(keyword, f.memberName) &&
      (!status || f.status === status))
    return ok(paginate(items, page, pageSize))
  }
  if (path === '/fines' && method === 'POST') {
    if (!can('fines.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const member = state.members.find(m => m.id === body.memberId)
    if (!member) return fail(ApiCodes.Member.NotFound, 'member not found')
    if (!['Overdue', 'Lost', 'Damaged'].includes(body.reason)) {
      return fail(ApiCodes.Fine.InvalidReason, 'invalid fine reason')
    }
    if (!(Number(body.amount) > 0)) {
      return fail(ApiCodes.Fine.InvalidAmount, 'fine amount must be greater than zero')
    }
    const fine: Fine = {
      id: uid('fine'),
      memberId: member.id,
      memberName: member.name,
      borrowingRecordId: body.borrowingRecordId ?? null,
      amount: Number(body.amount),
      reason: body.reason,
      status: 'Unpaid',
      createdAt: now,
      paidAt: null,
      updatedAt: now
    }
    state.fines.push(fine)
    return ok(fine)
  }
  const fineDetail = path.match(/^\/fines\/([^/]+)$/)
  if (fineDetail && method === 'GET') {
    const fine = state.fines.find(f => f.id === fineDetail[1])
    return fine ? ok(fine) : fail(ApiCodes.Fine.NotFound, 'fine not found')
  }
  const fineAction = path.match(/^\/fines\/([^/]+)\/(pay|waive)$/)
  if (fineAction && method === 'POST') {
    if (!can('fines.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const fine = state.fines.find(f => f.id === fineAction[1])
    if (!fine) return fail(ApiCodes.Fine.NotFound, 'fine not found')
    if (fine.status !== 'Unpaid') {
      return fineAction[2] === 'pay'
        ? fail(ApiCodes.Fine.InvalidStatusForPay, 'only unpaid fines can be paid')
        : fail(ApiCodes.Fine.InvalidStatusForWaive, 'only unpaid fines can be waived')
    }
    fine.status = fineAction[2] === 'pay' ? 'Paid' : 'Waived'
    fine.paidAt = fineAction[2] === 'pay' ? now : null
    fine.updatedAt = now
    return ok(fine)
  }

  // ---- 通知 ----
  if (path === '/notifications' && method === 'GET') {
    const isRead = q.get('isRead')
    const items = state.notifications.filter(n => isRead === null || String(n.isRead) === isRead)
    return ok(paginate(items, page, pageSize))
  }
  if (path === '/notifications/unread-count' && method === 'GET') {
    return ok({ unreadCount: state.notifications.filter(n => !n.isRead).length })
  }
  if (path === '/notifications/read-all' && method === 'POST') {
    state.notifications.forEach(n => { n.isRead = true; n.readAt = now })
    return ok(null)
  }
  const notifRead = path.match(/^\/notifications\/([^/]+)\/read$/)
  if (notifRead && method === 'POST') {
    const notification = state.notifications.find(n => n.id === notifRead[1])
    if (!notification) return fail(ApiCodes.Common.NotFound, 'notification not found')
    notification.isRead = true
    notification.readAt = now
    return ok(notification)
  }
  const notifDetail = path.match(/^\/notifications\/([^/]+)$/)
  if (notifDetail && method === 'GET') {
    const notification = state.notifications.find(n => n.id === notifDetail[1])
    return notification ? ok(notification) : fail(ApiCodes.Common.NotFound, 'notification not found')
  }

  // ---- 报表 ----
  if (path === '/reports/statistics' && method === 'GET') {
    return ok({
      totalBorrowings: state.borrowings.length,
      activeBorrowings: state.borrowings.filter(b => b.status === 'Borrowed').length,
      overdueBorrowings: state.borrowings.filter(b => b.status === 'Overdue').length,
      returnedToday: state.borrowings.filter(b => b.returnDate === today).length,
      totalFinesAmount: state.fines.filter(f => f.status === 'Unpaid').reduce((s, f) => s + f.amount, 0),
      unpaidFinesCount: state.fines.filter(f => f.status === 'Unpaid').length
    })
  }
  if (path === '/reports/popular-books' && method === 'GET') {
    const topN = Number(q.get('topN') ?? 10)
    return ok(state.books.slice(0, topN).map(b => ({
      bookId: b.id,
      title: b.title,
      isbn: b.isbn,
      author: b.author,
      borrowCount: state.borrowings.filter(r => r.bookId === b.id).length
    })))
  }
  if (path === '/reports/overdue' && method === 'GET') {
    const items = state.borrowings
      .filter(b => b.status === 'Overdue')
      .map(b => ({
        borrowingId: b.id,
        bookId: b.bookId,
        bookTitle: b.bookTitle,
        memberId: b.memberId,
        memberName: b.memberName,
        borrowDate: b.borrowDate,
        dueDate: b.dueDate,
        daysOverdue: 3
      }))
    return ok(paginate(items, page, pageSize))
  }
  if (path === '/reports/daily-trend' && method === 'GET') {
    return ok([
      { date: '2026-01-13', borrowCount: 2, returnCount: 1 },
      { date: '2026-01-14', borrowCount: 3, returnCount: 2 },
      { date: '2026-01-15', borrowCount: 1, returnCount: 4 }
    ])
  }

  // ---- 用户与角色 ----
  if (path === '/users' && method === 'GET') return ok(state.users)
  if (path === '/users' && method === 'POST') {
    if (!can('users.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    if (state.users.some(u => u.userName === body.userName)) {
      return fail(50001, 'username already exists')
    }
    const user: User = {
      id: uid('user'),
      userName: body.userName,
      displayName: body.displayName,
      email: body.email,
      isActive: true,
      createdAt: now,
      lastLoginAt: null,
      roles: state.roles.filter(r => (body.roleIds ?? []).includes(r.id)).map(r => r.name)
    }
    state.users.push(user)
    return ok(user)
  }
  const userDetail = path.match(/^\/users\/([^/]+)$/)
  if (userDetail) {
    const user = state.users.find(u => u.id === userDetail[1])
    if (!user) return fail(ApiCodes.Common.NotFound, 'user not found')
    if (method === 'GET') return ok(user)
    if (method === 'PUT') {
      user.displayName = body.displayName
      user.email = body.email
      return ok(user)
    }
  }
  const userRoles = path.match(/^\/users\/([^/]+)\/roles$/)
  if (userRoles && method === 'PUT') {
    const user = state.users.find(u => u.id === userRoles[1])
    if (!user) return fail(ApiCodes.Common.NotFound, 'user not found')
    user.roles = state.roles.filter(r => (body.roleIds ?? []).includes(r.id)).map(r => r.name)
    return ok(user)
  }
  const userStatus = path.match(/^\/users\/([^/]+)\/status$/)
  if (userStatus && method === 'PUT') {
    const user = state.users.find(u => u.id === userStatus[1])
    if (!user) return fail(ApiCodes.Common.NotFound, 'user not found')
    user.isActive = Boolean(body.isActive)
    return ok(user)
  }
  const userForceLogout = path.match(/^\/users\/([^/]+)\/force-logout$/)
  if (userForceLogout && method === 'POST') return ok(null)
  const userReset = path.match(/^\/users\/([^/]+)\/reset-password$/)
  if (userReset && method === 'POST') return ok(null)

  if (path === '/roles' && method === 'GET') return ok(state.roles)
  if (path === '/roles' && method === 'POST') {
    if (!can('roles.create')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    if (state.roles.some(r => r.name === body.name)) {
      return fail(50005, 'role name already exists')
    }
    const role: Role = {
      id: uid('role'),
      name: body.name,
      description: body.description ?? null,
      isSystem: false,
      permissions: body.permissions ?? []
    }
    state.roles.push(role)
    return ok(role)
  }
  if (path === '/roles/permissions' && method === 'GET') return ok(state.permissions)
  const roleDetail = path.match(/^\/roles\/([^/]+)$/)
  if (roleDetail && method === 'PUT') {
    if (!can('roles.edit')) return fail(ApiCodes.Common.Forbidden, 'forbidden')
    const role = state.roles.find(r => r.id === roleDetail[1])
    if (!role) return fail(50003, 'role not found')
    role.name = body.name
    role.description = body.description ?? null
    role.permissions = body.permissions ?? []
    return ok(role)
  }

  // ---- 存储 ----
  if (path === '/storage/upload/presign' && method === 'POST') {
    return ok({
      uploadId: uid('upload'),
      objectKey: `covers/${uid('obj')}`,
      uploadUrl: 'http://localhost:5173/__mock-upload__',
      expiresAtUtc: '2099-01-01T00:00:00Z'
    })
  }

  return fail(ApiCodes.Common.NotFound, `unhandled mock route: ${method} ${path}`)
}

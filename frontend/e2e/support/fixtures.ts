import { test as base, expect, type Page } from '@playwright/test'
import {
  ADMIN_USER,
  READONLY_USER,
  VALID_CAPTCHA_CODE,
  createInitialState,
  resolveRequest,
  type MockState
} from './mockApi'

export { expect }

export interface Fixtures {
  /** 内存态业务数据，可在用例中直接断言或预置 */
  state: MockState
  /** 已登录管理员的页面 */
  adminPage: Page
  /** 已登录只读用户的页面 */
  viewerPage: Page
  /** 匿名页面，未注入登录态 */
  anonymousPage: Page
}

/**
 * 为页面挂载 /api/** 拦截器
 * 所有请求由内存态模拟层应答，不依赖任何外部基础设施
 * 登录用户依据请求头中的 Bearer 令牌解析，与前端真实鉴权链路一致
 */
async function attachMockApi(page: Page, state: MockState) {
  await page.route('**/__mock-upload__', route => route.fulfill({ status: 200, body: '' }))

  await page.route('**/api/**', async route => {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const raw = request.postData()
    let body: unknown = null
    if (raw) {
      try {
        body = JSON.parse(raw)
      } catch {
        body = raw
      }
    }

    const authorization = request.headers()['authorization'] ?? ''
    const token = authorization.replace(/^Bearer\s+/i, '').trim()
    const authUser = token === `token-${ADMIN_USER.userName}`
      ? ADMIN_USER
      : token === `token-${READONLY_USER.userName}`
        ? READONLY_USER
        : null

    const envelope = resolveRequest(state, method, url, body, authUser)
    await route.fulfill({
      status: 200,
      contentType: 'application/json; charset=utf-8',
      body: JSON.stringify(envelope)
    })
  })
}

/**
 * 直接注入登录态，跳过登录页
 * 前端把 token 与用户信息存放在 localStorage
 * 使用 sessionStorage 标记保证只在首次加载注入，避免会话失效跳登录页后被重新写回
 */
async function seedSession(page: Page, user: typeof ADMIN_USER) {
  await page.addInitScript(
    ({ token, userJson }) => {
      if (sessionStorage.getItem('__e2e_session_seeded__')) {
        return
      }
      sessionStorage.setItem('__e2e_session_seeded__', '1')
      localStorage.setItem('accessToken', token)
      localStorage.setItem('currentUser', userJson)
    },
    { token: `token-${user.userName}`, userJson: JSON.stringify(user) }
  )
}

export const test = base.extend<Fixtures>({
  state: async ({}, use) => {
    await use(createInitialState())
  },

  adminPage: async ({ page, state }, use) => {
    await seedSession(page, ADMIN_USER)
    await attachMockApi(page, state)
    await use(page)
  },

  viewerPage: async ({ page, state }, use) => {
    await seedSession(page, READONLY_USER)
    await attachMockApi(page, state)
    await use(page)
  },

  anonymousPage: async ({ page, state }, use) => {
    await attachMockApi(page, state)
    await use(page)
  }
})

/**
 * 通过登录页完成真实登录流程
 * @param page 匿名页面
 * @param userName 用户名
 * @param password 密码
 */
export async function loginViaForm(page: Page, userName: string, password: string) {
  await page.goto('/login')
  await page.getByPlaceholder('请输入用户名').fill(userName)
  await page.getByPlaceholder('请输入密码').fill(password)
  await page.getByPlaceholder('请输入验证码').fill(VALID_CAPTCHA_CODE)
  await page.getByRole('button', { name: '登 录' }).click()
}

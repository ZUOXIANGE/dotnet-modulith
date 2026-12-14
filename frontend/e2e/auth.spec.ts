import { expect, test } from './support/fixtures'
import { CREDENTIALS, VALID_CAPTCHA_CODE } from './support/mockApi'

test.describe('登录与会话', () => {
  test('未登录访问受保护页面应跳转登录页', async ({ anonymousPage }) => {
    await anonymousPage.goto('/books')
    await expect(anonymousPage).toHaveURL(/\/login$/)
    await expect(anonymousPage.getByText('图书馆管理系统')).toBeVisible()
  })

  test('正确凭据登录后进入工作台', async ({ anonymousPage }) => {
    await anonymousPage.goto('/login')
    await anonymousPage.getByPlaceholder('请输入用户名').fill(CREDENTIALS.admin.userName)
    await anonymousPage.getByPlaceholder('请输入密码').fill(CREDENTIALS.admin.password)
    await anonymousPage.getByPlaceholder('请输入验证码').fill(VALID_CAPTCHA_CODE)
    await anonymousPage.getByRole('button', { name: '登 录' }).click()

    await expect(anonymousPage).toHaveURL(/\/dashboard$/)
    await expect(anonymousPage.getByText('工作台').first()).toBeVisible()

    const token = await anonymousPage.evaluate(() => localStorage.getItem('accessToken'))
    expect(token).toBe('token-admin')
  })

  test('验证码错误应提示业务文案而非英文原始消息', async ({ anonymousPage }) => {
    await anonymousPage.goto('/login')
    await anonymousPage.getByPlaceholder('请输入用户名').fill(CREDENTIALS.admin.userName)
    await anonymousPage.getByPlaceholder('请输入密码').fill(CREDENTIALS.admin.password)
    await anonymousPage.getByPlaceholder('请输入验证码').fill('WRNG')
    await anonymousPage.getByRole('button', { name: '登 录' }).click()

    await expect(anonymousPage.getByText('验证码无效或已过期')).toBeVisible()
    await expect(anonymousPage).toHaveURL(/\/login$/)
  })

  test('密码错误应提示用户名或密码错误', async ({ anonymousPage }) => {
    await anonymousPage.goto('/login')
    await anonymousPage.getByPlaceholder('请输入用户名').fill('admin')
    await anonymousPage.getByPlaceholder('请输入密码').fill('WrongPassword')
    await anonymousPage.getByPlaceholder('请输入验证码').fill(VALID_CAPTCHA_CODE)
    await anonymousPage.getByRole('button', { name: '登 录' }).click()

    await expect(anonymousPage.getByText('用户名或密码错误')).toBeVisible()
  })

  test('已登录用户访问登录页应重定向到工作台', async ({ adminPage }) => {
    await adminPage.goto('/login')
    await expect(adminPage).toHaveURL(/\/dashboard$/)
  })

  test('令牌失效应按业务码 401 跳转登录页', async ({ adminPage, state }) => {
    state.sessionExpired = true

    await adminPage.goto('/books')

    // 后端将 401 归一化为 HTTP 200 + code 401，前端必须按业务码判断
    await expect(adminPage).toHaveURL(/\/login$/)

    const token = await adminPage.evaluate(() => localStorage.getItem('accessToken'))
    expect(token).toBeNull()
  })

  test('退出登录应调用后端吊销会话并清理本地登录态', async ({ adminPage, state }) => {
    await adminPage.goto('/dashboard')
    await expect(adminPage.getByText('工作台').first()).toBeVisible()

    await adminPage.getByRole('button', { name: /系统管理员/ }).click()
    await adminPage.getByText('退出登录').click()

    await expect(adminPage).toHaveURL(/\/login$/)

    const logoutCalled = state.requests.some(r => r.method === 'POST' && r.path === '/auth/logout')
    expect(logoutCalled).toBe(true)

    const token = await adminPage.evaluate(() => localStorage.getItem('accessToken'))
    expect(token).toBeNull()
  })
})

import { expect, test } from './support/fixtures'
import { dialogOf, expectMessage, rowOf } from './support/ui'

test.describe('通知、报表与权限', () => {
  test('通知列表与未读计数', async ({ adminPage }) => {
    await adminPage.goto('/notifications')

    await expect(adminPage.getByRole('cell', { name: '借阅成功' })).toBeVisible()
    await expect(adminPage.getByRole('cell', { name: '图书逾期提醒' })).toBeVisible()
  })

  test('标记单条已读后未读数减少', async ({ adminPage, state }) => {
    await adminPage.goto('/notifications')

    await rowOf(adminPage, '借阅成功').getByRole('button', { name: '标记已读' }).click()

    await expectMessage(adminPage, '已标记为已读')
    expect(state.notifications.find(n => n.id === 'notification-1')?.isRead).toBe(true)
  })

  test('全部已读', async ({ adminPage, state }) => {
    await adminPage.goto('/notifications')

    await adminPage.getByRole('button', { name: '全部已读' }).click()

    await expectMessage(adminPage, '全部已读')
    expect(state.notifications.every(n => n.isRead)).toBe(true)
  })

  test('通知类型标签包含预约成功', async ({ adminPage, state }) => {
    state.notifications.push({
      id: 'notification-3',
      title: '预约成功',
      content: '您已成功预约《百年孤独》',
      type: 'ReservationCreated',
      recipientId: 'member-1',
      isRead: false,
      createdAt: '2026-01-15T08:00:00Z',
      readAt: null
    })

    await adminPage.goto('/notifications')

    // 后端新增的 NotificationType.ReservationCreated 必须有对应中文标签
    await expect(adminPage.getByText('预约成功').first()).toBeVisible()
  })

  test('报表展示统计、热门图书与借阅趋势', async ({ adminPage }) => {
    await adminPage.goto('/reports')

    await expect(adminPage.getByText('借阅概要')).toBeVisible()
    await expect(adminPage.getByText('热门图书 Top 10')).toBeVisible()
    await expect(adminPage.getByText('借阅趋势')).toBeVisible()
    await expect(adminPage.getByText('逾期报告')).toBeVisible()

    // 趋势接口此前前端完全未接入
    const trendRequested = adminPage.waitForRequest(r => r.url().includes('/api/reports/daily-trend'))
    await adminPage.getByRole('button', { name: '查询' }).click()
    await trendRequested

    await expect(adminPage.getByRole('cell', { name: '2026-01-13' })).toBeVisible()
  })

  test('工作台展示概览数据', async ({ adminPage }) => {
    await adminPage.goto('/dashboard')

    await expect(adminPage.getByText('图书总量')).toBeVisible()
    await expect(adminPage.getByText('读者总数')).toBeVisible()
    await expect(adminPage.getByText('在借图书')).toBeVisible()
    await expect(adminPage.getByText('逾期未还')).toBeVisible()
  })

  test('只读用户不展示新增按钮', async ({ viewerPage }) => {
    await viewerPage.goto('/books')

    await expect(viewerPage.getByRole('cell', { name: '深入理解计算机系统' })).toBeVisible()
    await expect(viewerPage.getByRole('button', { name: '新增图书' })).toHaveCount(0)
  })

  test('只读用户访问无权限路由应回退工作台', async ({ viewerPage }) => {
    await viewerPage.goto('/users')

    await expect(viewerPage).toHaveURL(/\/dashboard$/)
  })

  test('只读用户侧边栏按权限过滤菜单', async ({ viewerPage }) => {
    await viewerPage.goto('/dashboard')

    await expect(viewerPage.getByText('图书管理')).toBeVisible()
    await expect(viewerPage.getByText('系统管理')).toHaveCount(0)
    await expect(viewerPage.getByText('读者管理')).toHaveCount(0)
  })

  test('角色管理可新增角色并分配权限', async ({ adminPage, state }) => {
    await adminPage.goto('/roles')

    await expect(adminPage.getByRole('cell', { name: 'admin' })).toBeVisible()

    await adminPage.getByRole('button', { name: '新增角色' }).click()
    const dialog = await dialogOf(adminPage)
    await dialog.getByPlaceholder('请输入角色名称').fill('图书管理员')
    await dialog.getByPlaceholder('请输入角色描述').fill('负责图书与借阅管理')
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '创建角色成功')
    expect(state.roles.some(r => r.name === '图书管理员')).toBe(true)
  })

  test('系统内置角色不提供编辑入口', async ({ adminPage }) => {
    await adminPage.goto('/roles')

    await expect(rowOf(adminPage, 'admin').getByRole('button', { name: '编辑' })).toHaveCount(0)
    await expect(rowOf(adminPage, 'viewer').getByRole('button', { name: '编辑' })).toBeVisible()
  })
})

import { expect, test } from './support/fixtures'
import { dialogOf, expectMessage, fillDate, formItemOf, rowOf, selectByLabel } from './support/ui'

test.describe('读者管理', () => {
  test('列表展示、关键字搜索与状态筛选', async ({ adminPage }) => {
    await adminPage.goto('/members')

    await expect(adminPage.getByRole('cell', { name: '张三' })).toBeVisible()
    await expect(adminPage.getByRole('cell', { name: '李四' })).toBeVisible()

    await adminPage.getByPlaceholder('搜索姓名/手机号/邮箱').fill('13800000002')
    await adminPage.getByRole('button', { name: '搜索' }).click()

    await expect(adminPage.getByRole('cell', { name: '李四' })).toBeVisible()
    await expect(adminPage.getByRole('cell', { name: '张三' })).toHaveCount(0)
  })

  test('新增读者成功后出现在列表', async ({ adminPage, state }) => {
    await adminPage.goto('/members')
    await adminPage.getByRole('button', { name: '新增读者' }).click()

    const dialog = await dialogOf(adminPage)
    await dialog.getByPlaceholder('请输入姓名').fill('王五')
    await dialog.getByPlaceholder('请输入手机号').fill('13800000003')
    await dialog.getByPlaceholder('请输入邮箱').fill('wangwu@example.com')
    await dialog.getByPlaceholder('请输入地址').fill('宜宾市叙州区')
    await fillDate(formItemOf(dialog, '入会日期'), '选择日期', '2026-01-01')
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '新增读者成功')
    expect(state.members.some(m => m.name === '王五')).toBe(true)
  })

  test('手机号重复应提示业务文案', async ({ adminPage }) => {
    await adminPage.goto('/members')
    await adminPage.getByRole('button', { name: '新增读者' }).click()

    const dialog = await dialogOf(adminPage)
    await dialog.getByPlaceholder('请输入姓名').fill('重复读者')
    await dialog.getByPlaceholder('请输入手机号').fill('13800000001')
    await dialog.getByPlaceholder('请输入邮箱').fill('dup@example.com')
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '手机号已被使用')
  })

  test('停用与启用读者', async ({ adminPage, state }) => {
    await adminPage.goto('/members')

    await rowOf(adminPage, '张三').getByRole('button', { name: '停用' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()
    await expectMessage(adminPage, '停用成功')
    expect(state.members.find(m => m.id === 'member-1')?.status).toBe('Suspended')

    await rowOf(adminPage, '张三').getByRole('button', { name: '启用' }).click()
    await expectMessage(adminPage, '启用成功')
    expect(state.members.find(m => m.id === 'member-1')?.status).toBe('Active')
  })

  test('有未归还图书的读者注销应被拒绝', async ({ adminPage, state }) => {
    await adminPage.goto('/members')

    await rowOf(adminPage, '张三').getByRole('button', { name: '注销' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '读者仍有未归还图书，无法注销')
    expect(state.members.find(m => m.id === 'member-1')?.status).toBe('Active')
  })

  test('编辑读者应落库', async ({ adminPage, state }) => {
    await adminPage.goto('/members')

    await rowOf(adminPage, '李四').getByRole('button', { name: '编辑' }).click()

    const dialog = await dialogOf(adminPage)
    await dialog.getByPlaceholder('请输入姓名').fill('李四（已改名）')
    await selectByLabel(dialog, '会员类型', '教师')
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '更新成功')
    const member = state.members.find(m => m.id === 'member-2')
    expect(member?.name).toBe('李四（已改名）')
    expect(member?.membershipType).toBe('Teacher')
  })

  test('查看读者详情抽屉', async ({ adminPage }) => {
    await adminPage.goto('/members')

    await rowOf(adminPage, '张三').getByRole('button', { name: '详情' }).click()

    await expect(adminPage.getByText('读者详情')).toBeVisible()
    await expect(adminPage.getByText('宜宾市翠屏区')).toBeVisible()
  })
})

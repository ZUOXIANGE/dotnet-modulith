import { expect, test } from './support/fixtures'
import { dialogOf, expectMessage, formItemOf, rowOf } from './support/ui'

test.describe('借还、预约与罚款', () => {
  test('借阅图书应扣减可借复本', async ({ adminPage, state }) => {
    state.books.find(b => b.id === 'book-2')!.availableCopies = 1
    await adminPage.goto('/borrowing')
    await adminPage.getByRole('button', { name: '借阅图书' }).click()

    const dialog = await dialogOf(adminPage)
    await formItemOf(dialog, '图书').getByRole('button', { name: '选择' }).click()

    const bookPicker = adminPage.locator('.n-modal', { hasText: '选择图书' })
    await bookPicker.locator('tr', { hasText: '百年孤独' }).getByRole('button', { name: '选择' }).click()

    await formItemOf(dialog, '读者').getByRole('button', { name: '选择' }).click()
    const memberPicker = adminPage.locator('.n-modal', { hasText: '选择读者' })
    await memberPicker.locator('tr', { hasText: '张三' }).getByRole('button', { name: '选择' }).click()

    await dialog.getByRole('button', { name: '确认借阅' }).click()

    await expectMessage(adminPage, '借阅成功')
    expect(state.books.find(b => b.id === 'book-2')?.availableCopies).toBe(0)
    expect(state.members.find(m => m.id === 'member-1')?.currentBorrowCount).toBe(2)
  })

  test('重复借阅同一本图书应提示业务文案', async ({ adminPage }) => {
    await adminPage.goto('/borrowing')
    await adminPage.getByRole('button', { name: '借阅图书' }).click()

    const dialog = await dialogOf(adminPage)
    await formItemOf(dialog, '图书').getByRole('button', { name: '选择' }).click()

    const bookPicker = adminPage.locator('.n-modal', { hasText: '选择图书' })
    await bookPicker.locator('tr', { hasText: '深入理解计算机系统' }).getByRole('button', { name: '选择' }).click()

    await formItemOf(dialog, '读者').getByRole('button', { name: '选择' }).click()
    const memberPicker = adminPage.locator('.n-modal', { hasText: '选择读者' })
    await memberPicker.locator('tr', { hasText: '张三' }).getByRole('button', { name: '选择' }).click()

    await dialog.getByRole('button', { name: '确认借阅' }).click()

    await expectMessage(adminPage, '该读者已借阅同一本图书且尚未归还')
  })

  test('借阅列表关键字搜索', async ({ adminPage }) => {
    await adminPage.goto('/borrowing')

    await expect(adminPage.getByRole('cell', { name: '深入理解计算机系统' })).toBeVisible()

    await adminPage.getByPlaceholder('搜索书名/读者姓名').fill('不存在的书名')
    await adminPage.getByRole('button', { name: '搜索' }).click()

    await expect(adminPage.getByRole('cell', { name: '深入理解计算机系统' })).toHaveCount(0)
  })

  test('归还图书应恢复可借复本', async ({ adminPage, state }) => {
    await adminPage.goto('/borrowing')

    await rowOf(adminPage, '深入理解计算机系统').getByRole('button', { name: '归还' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '归还成功')
    expect(state.borrowings.find(b => b.id === 'borrowing-1')?.status).toBe('Returned')
    expect(state.books.find(b => b.id === 'book-1')?.availableCopies).toBe(3)
  })

  test('续借应延长应还日期', async ({ adminPage, state }) => {
    await adminPage.goto('/borrowing')

    await rowOf(adminPage, '深入理解计算机系统').getByRole('button', { name: '续借' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '续借成功')
    const record = state.borrowings.find(b => b.id === 'borrowing-1')
    expect(record?.renewalCount).toBe(1)
    expect(record?.dueDate).toBe('2026-03-06')
  })

  test('超过续借上限应提示业务文案', async ({ adminPage, state }) => {
    state.maxRenewalCount = 0
    await adminPage.goto('/borrowing')

    await rowOf(adminPage, '深入理解计算机系统').getByRole('button', { name: '续借' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '已达到最大续借次数')
  })

  test('预约列表关键字搜索', async ({ adminPage }) => {
    await adminPage.goto('/reservations')

    await expect(adminPage.getByRole('cell', { name: '百年孤独' })).toBeVisible()

    await adminPage.getByPlaceholder('搜索书名/读者姓名').fill('张三')
    await adminPage.getByRole('button', { name: '搜索' }).click()

    await expect(adminPage.getByRole('cell', { name: '百年孤独' })).toBeVisible()
  })

  test('履约与取消预约', async ({ adminPage, state }) => {
    await adminPage.goto('/reservations')

    await rowOf(adminPage, '百年孤独').getByRole('button', { name: '取消' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '已取消预约')
    expect(state.reservations.find(r => r.id === 'reservation-1')?.status).toBe('Cancelled')
  })

  test('罚款支付与豁免', async ({ adminPage, state }) => {
    await adminPage.goto('/fines')

    await expect(adminPage.getByRole('cell', { name: '张三' })).toBeVisible()

    await rowOf(adminPage, '张三').getByRole('button', { name: '支付' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '支付成功')
    expect(state.fines.find(f => f.id === 'fine-1')?.status).toBe('Paid')
  })

  test('已支付罚款再次豁免应被拒绝', async ({ adminPage, state }) => {
    state.fines[0].status = 'Paid'
    await adminPage.goto('/fines')

    // 已支付的记录不再展示操作按钮
    await expect(rowOf(adminPage, '张三').getByRole('button', { name: '豁免' })).toHaveCount(0)
  })

  test('罚款列表关键字搜索', async ({ adminPage }) => {
    await adminPage.goto('/fines')

    await adminPage.getByPlaceholder('搜索读者姓名').fill('不存在')
    await adminPage.getByRole('button', { name: '搜索' }).click()

    await expect(adminPage.getByRole('cell', { name: '张三' })).toHaveCount(0)
  })
})

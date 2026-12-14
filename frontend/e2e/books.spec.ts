import { expect, test } from './support/fixtures'
import { dialogOf, expectMessage, fillDate, rowOf, selectOption } from './support/ui'

/**
 * 填写新增/编辑图书表单的必填项
 */
async function fillBookForm(
  page: Awaited<ReturnType<typeof dialogOf>>,
  values: { isbn: string; title: string; author: string; publisher: string; publishDate: string }
) {
  await page.getByPlaceholder('请输入ISBN').fill(values.isbn)
  await page.getByPlaceholder('请输入书名').fill(values.title)
  await page.getByPlaceholder('请输入作者').fill(values.author)
  await page.getByPlaceholder('请输入出版社').fill(values.publisher)
  await fillDate(page, '选择日期', values.publishDate)
  await selectOption(page, '请选择分类', '计算机')
}

test.describe('图书与分类', () => {
  test('列表展示与关键字搜索', async ({ adminPage }) => {
    await adminPage.goto('/books')

    await expect(adminPage.getByRole('cell', { name: '深入理解计算机系统' })).toBeVisible()
    await expect(adminPage.getByRole('cell', { name: '百年孤独' })).toBeVisible()

    await adminPage.getByPlaceholder('搜索书名/ISBN/作者').fill('百年')
    await adminPage.getByRole('button', { name: '搜索' }).click()

    await expect(adminPage.getByRole('cell', { name: '百年孤独' })).toBeVisible()
    await expect(adminPage.getByRole('cell', { name: '深入理解计算机系统' })).toHaveCount(0)
  })

  test('新增图书成功后出现在列表', async ({ adminPage, state }) => {
    await adminPage.goto('/books')
    await adminPage.getByRole('button', { name: '新增图书' }).click()

    const dialog = await dialogOf(adminPage)
    await fillBookForm(dialog, {
      isbn: '978-7-999-88888-8',
      title: '代码大全',
      author: '史蒂夫·迈克康奈尔',
      publisher: '电子工业出版社',
      publishDate: '2020-01-01'
    })
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '新增图书成功')
    await expect(adminPage.getByRole('cell', { name: '代码大全' })).toBeVisible()
    expect(state.books.some(b => b.title === '代码大全')).toBe(true)
  })

  test('ISBN 重复应提示业务文案而非英文原始消息', async ({ adminPage }) => {
    await adminPage.goto('/books')
    await adminPage.getByRole('button', { name: '新增图书' }).click()

    const dialog = await dialogOf(adminPage)
    await fillBookForm(dialog, {
      isbn: '978-7-111-11111-1',
      title: '重复图书',
      author: '某作者',
      publisher: '某出版社',
      publishDate: '2020-01-01'
    })
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, 'ISBN 已存在')
  })

  test('编辑图书应落库', async ({ adminPage, state }) => {
    await adminPage.goto('/books')

    await rowOf(adminPage, '深入理解计算机系统').getByRole('button', { name: '编辑' }).click()

    const dialog = await dialogOf(adminPage)
    await dialog.getByPlaceholder('请输入书名').fill('深入理解计算机系统（第三版）')
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '更新成功')
    expect(state.books.find(b => b.id === 'book-1')?.title).toBe('深入理解计算机系统（第三版）')
  })

  test('删除图书需二次确认', async ({ adminPage, state }) => {
    await adminPage.goto('/books')

    await rowOf(adminPage, '百年孤独').getByRole('button', { name: '删除' }).click()

    await expect(adminPage.getByText('确定要删除图书《百年孤独》吗？')).toBeVisible()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '删除成功')
    expect(state.books.some(b => b.id === 'book-2')).toBe(false)
  })

  test('查看图书详情抽屉', async ({ adminPage }) => {
    await adminPage.goto('/books')

    await rowOf(adminPage, '深入理解计算机系统').getByRole('button', { name: '详情' }).click()

    await expect(adminPage.getByText('图书详情')).toBeVisible()
    await expect(adminPage.getByText('计算机系统经典教材')).toBeVisible()
  })

  test('分类管理可新增与删除', async ({ adminPage, state }) => {
    await adminPage.goto('/categories')

    await expect(adminPage.getByRole('cell', { name: '文学', exact: true })).toBeVisible()

    await adminPage.getByRole('button', { name: '新增分类' }).click()
    const dialog = await dialogOf(adminPage)
    await dialog.getByPlaceholder('请输入分类名称').fill('历史')
    await dialog.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '新增分类成功')
    expect(state.categories.some(c => c.name === '历史')).toBe(true)

    await rowOf(adminPage, '历史').getByRole('button', { name: '删除' }).click()
    await adminPage.getByRole('button', { name: '确认' }).click()

    await expectMessage(adminPage, '删除成功')
    expect(state.categories.some(c => c.name === '历史')).toBe(false)
  })
})

import type { Locator, Page } from '@playwright/test'
import { expect } from '@playwright/test'

/**
 * 等待并返回当前打开的 naive-ui 弹窗
 */
export async function dialogOf(page: Page): Promise<Locator> {
  const dialog = page.getByRole('dialog')
  await dialog.waitFor({ state: 'visible' })
  return dialog
}

/**
 * 定位表单中指定标签对应的控件区域
 * 表单中存在多个同占位符的控件（如多个日期选择器）时用于消歧
 * @param container 限定作用域的容器
 * @param label 表单标签文案
 */
export function formItemOf(container: Locator, label: string): Locator {
  return container.locator('.n-form-item').filter({ hasText: label }).first()
}

/**
 * 在 naive-ui 日期选择器中填入日期
 * 组件内部渲染为带 placeholder 的输入框，直接输入后回车确认
 * @param container 限定作用域的容器
 * @param placeholder 日期输入框的占位文案
 * @param value yyyy-MM-dd 格式日期
 */
export async function fillDate(container: Locator, placeholder: string, value: string): Promise<void> {
  const input = container.getByPlaceholder(placeholder)
  await input.click()
  await input.fill(value)
  await input.press('Enter')
  await expect(input).toHaveValue(value)
}

/**
 * 在指定表单标签对应的下拉选择器中选中选项
 * 占位文案节点会被 .n-base-selection-label 遮挡，需点击外层 .n-base-selection
 * 选项面板通过 teleport 渲染在 body 上，因此用 page 而非 container 定位
 * @param container 限定作用域的容器
 * @param label 表单标签文案
 * @param optionText 选项文案
 */
export async function selectByLabel(
  container: Locator,
  label: string,
  optionText: string
): Promise<void> {
  await formItemOf(container, label).locator('.n-base-selection').click()
  const option = container.page().locator('.n-base-select-option', { hasText: optionText })
  await option.first().click()
}

/**
 * 在 naive-ui 下拉选择器中选中选项
 * @param container 限定作用域的容器
 * @param placeholder 选择器的占位文案
 * @param optionText 选项文案
 */
export async function selectOption(
  container: Locator,
  placeholder: string,
  optionText: string
): Promise<void> {
  const selection = container
    .locator('.n-base-selection')
    .filter({ has: container.page().getByText(placeholder, { exact: true }) })
    .first()
  await selection.click()

  const option = container.page().locator('.n-base-select-option', { hasText: optionText })
  await option.first().click()
}

/**
 * 等待 naive-ui 的全局消息提示出现
 * @param page 页面
 * @param text 提示文案
 */
export async function expectMessage(page: Page, text: string): Promise<void> {
  await expect(page.locator('.n-message', { hasText: text })).toBeVisible()
}

/**
 * 定位包含指定文本的表格行
 * @param page 页面
 * @param text 行内任意文本
 */
export function rowOf(page: Page, text: string): Locator {
  return page.locator('tr', { hasText: text })
}

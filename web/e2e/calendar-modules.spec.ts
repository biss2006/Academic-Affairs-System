import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test.beforeEach(async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'spring', name: '春季', isCurrent: true }] }))
})

test('changing the holiday year requires a new preview before sync', async ({ page }) => {
  const saves: unknown[] = []
  await page.route('**/api/academic-calendar/holidays/*', route => {
    const request = route.request()
    if (request.method() === 'PUT') {
      saves.push(request.postDataJSON())
      return route.fulfill({ json: { syncedCount: 1, sourceDayCount: 1 } })
    }
    const year = request.url().split('/').pop()
    return route.fulfill({ json: { days: [{ name: '元旦', date: year + '-01-01', isOffDay: true }] } })
  })
  await page.goto('/academic-calendar')
  await page.getByRole('button', { name: '同步法定节假日' }).click()
  const submit = page.getByRole('button', { name: '同步到当前学期' })
  await expect(submit).toBeEnabled()
  const year = page.getByRole('spinbutton')
  await year.press('ArrowUp')
  await expect(submit).toBeDisabled()
  const selected = Number(await year.inputValue())
  await page.getByRole('button', { name: '预览数据' }).click()
  await expect(page.locator('.holiday-preview-list')).toContainText(selected + '-01-01')
  await submit.click()
  await page.getByRole('button', { name: '确认同步' }).click()
  await expect.poll(() => saves).toEqual([{ academicTermId: 'spring', year: selected }])
})

test('calendar editor retains the event draft across a failed save', async ({ page }) => {
  const saves: unknown[] = []
  await page.route('**/api/academic-calendar', route => {
    saves.push(route.request().postDataJSON())
    return route.fulfill({ status: saves.length === 1 ? 409 : 200, json: {} })
  })
  await page.goto('/academic-calendar')
  await page.getByRole('button', { name: '新增日程' }).click()
  const dialog = page.getByRole('dialog')
  const name = dialog.locator('input[maxlength="120"]')
  await name.fill('  教研会议  ')
  const save = dialog.locator('.el-dialog__footer .el-button--primary')
  await save.click()
  await expect.poll(() => saves.length).toBe(1)
  await expect(name).toHaveValue('  教研会议  ')
  await save.click()
  await expect(dialog).toBeHidden()
  expect(saves).toEqual(Array(2).fill(expect.objectContaining({ title: '教研会议', academicTermId: 'spring', endsOn: null })))
})

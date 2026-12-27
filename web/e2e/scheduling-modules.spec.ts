import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

const term = { id: 'spring', name: '春季学期', isCurrent: true }

test('new schedule version uses the active term and next version', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [term] }))
  const writes: unknown[] = []
  await page.route('**/api/schedules/plans*', route => {
    if (route.request().method() === 'POST') writes.push(route.request().postDataJSON())
    return route.fulfill({ json: [] })
  })
  await page.goto('/schedules')
  await page.getByRole('button', { name: '新建排课版本' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-input input').first().fill('春季排课')
  await dialog.locator('.el-dialog__footer .el-button--primary').click()
  await expect.poll(() => writes).toEqual([{ academicTermId: 'spring', name: '春季排课', version: 'V1', notes: '' }])
})

test('student enables personal timetable subscription', async ({ page }) => {
  await moduleSession(page, 'Student')
  const root = '**/api/timetables/'
  await page.route(root + 'options', route => route.fulfill({ json: { terms: [term], classes: [], colleges: [], majors: [] } }))
  await page.route(root + 'mine?*', route => route.fulfill({ json: {
    term: { ...term, startDate: '2026-03-01', totalWeeks: 16 }, subject: { name: '我的课表' },
    entries: [], slots: [], examEntries: [], experimentEntries: [],
  } }))
  await page.route(root + 'mine/calendar-subscription', route => route.fulfill({ json: {
    isEnabled: route.request().method() === 'POST', feedPath: 'timetables/test.ics',
  } }))
  await page.goto('/my-timetable')
  await page.getByRole('button', { name: '订阅日历' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: '启用个人日历订阅' }).click()
  await expect(dialog).toContainText('订阅已启用')
  await expect(dialog.locator('input')).toHaveValue(/\/api\/timetables\/test\.ics$/)
})

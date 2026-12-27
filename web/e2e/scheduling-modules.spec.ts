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

test('draft resumes automatic scheduling and edits the selected task constraint', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/schedules/'
  const plan = { id: 'draft', name: '春季排课', status: 'Draft', entries: [] }
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [term] }))
  await page.route(root + 'plans?*', route => route.fulfill({ json: [plan] }))
  await page.route(root + 'plans/draft', route => route.fulfill({ json: plan }))
  await page.route(root + 'plans/draft/publish-job', route => route.fulfill({ status: 204 }))
  await page.route(root + 'plans/draft/auto-schedule-job', route => route.fulfill({ json: { id: 'job', status: 'Queued' } }))
  await page.route(root + 'auto-schedule-jobs/job', route => route.fulfill({ json: {
    id: 'job', status: 'Succeeded', createdEntries: 2, messages: [],
  } }))
  await page.route(root + 'constraints?*', route => route.fulfill({ json: [{
    id: 'lab', name: '实验课', taskNumber: '001', teacherNames: [], schedulingMode: 'Standard',
    allowedDayOfWeeks: [2], allowedExperimentVenueNatures: 6, allowedClassroomIds: [], allowedExperimentClassroomIds: [],
  }] }))
  const writes: unknown[] = []
  await page.route(root + 'constraints/lab', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/schedules')
  await expect(page.locator('.auto-schedule-progress.is-succeeded')).toBeVisible()
  await page.getByRole('button', { name: '排课规则与作息' }).click()
  await page.getByRole('tab', { name: '课程排课约束' }).click()
  await page.getByRole('button', { name: '设置约束' }).click()
  await page.locator('.el-dialog:visible .el-dialog__footer .el-button--primary').click()
  await expect.poll(() => writes).toEqual([expect.objectContaining({ allowedDayOfWeeks: [2], allowedExperimentVenueNatures: 6 })])
})

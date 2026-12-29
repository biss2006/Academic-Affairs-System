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

test('timetable places overlapping lessons side by side and exports the selected classes', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/timetables/'
  const classes = ['A', 'B'].map(id => ({ id, name: id, code: id, grade: 2026 }))
  const options = { classes, colleges: [], majors: [], terms: [term] }
  await page.route(root + 'options', route => route.fulfill({ json: options }))
  await page.route(root + 'management/options?*', route => route.fulfill({ json: {
    ...options, teachers: [], classrooms: [], campuses: [], buildings: [],
    plans: [{ id: 'v1', status: 'Published', version: 'V1' }],
  } }))
  await page.route(root + 'management/query?*', route => route.fulfill({ json: {
    term: { ...term, startDate: '2024-01-01', endDate: '2024-02-01' }, subject: classes[0],
    slots: [], examEntries: [], experimentEntries: [], flexibleCourses: [],
    entries: [[1, 1], [1, 2], [1, 4], [2, 1]].map(([dayOfWeek, startPeriod], index) => ({
      id: String(index), dayOfWeek, startPeriod, periodCount: 2, courseName: 'Course ' + index,
      startWeek: 1, endWeek: 4, weekPattern: 'All', teacherNames: [],
    })),
  } }))
  const exports: unknown[] = []
  await page.route(root + 'management/export/batch.xlsx', route => {
    exports.push(route.request().postDataJSON())
    return route.fulfill({ body: 'mock', contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })
  })
  await page.goto('/class-timetable')
  const blocks = page.locator('.course-block')
  await expect(blocks).toHaveCount(4)
  const widths = await blocks.evaluateAll(items => items.map(item => item.getBoundingClientRect().width))
  expect(widths[0]).toBeCloseTo(widths[1], 0)
  expect(widths[2]).toBeGreaterThan(widths[0] * 1.9)
  expect(widths[3]).toBeCloseTo(widths[2], 0)
  await page.getByText('日视图', { exact: true }).click()
  await expect(page.locator('.day-course-block')).toHaveCount(3)
  const panel = page.locator('.batch-export-panel')
  await panel.getByRole('button', { name: '全选筛选结果' }).click()
  await panel.getByRole('button', { name: '批量导出 Excel' }).click()
  await expect.poll(() => exports).toEqual([{
    resourceType: 'Class', resourceIds: ['A', 'B'], academicTermId: 'spring', schedulePlanId: 'v1',
  }])
  await page.locator('.resource-type-tabs label').nth(1).click()
  await expect(panel.getByRole('button', { name: '批量导出 PDF' })).toBeDisabled()
})

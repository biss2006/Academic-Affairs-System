import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

const term = { id: 'spring', name: '春季学期', isCurrent: true }

test('term setup previews periods, confirms once and resumes after visiting the calendar', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.setViewportSize({ width: 390, height: 844 })
  const terms = [{ ...term, isEnabled: true }, { id: 'next', name: '秋季学期', isEnabled: true }]
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: terms }))
  const slots = [{ periodNumber: 1, name: '晨课', startsAt: '08:00', endsAt: '08:45', isEnabled: true }]
  const writes: unknown[] = []
  await page.route('**/api/schedules/time-slots?academicTermId=spring', route => route.fulfill({ json: slots }))
  await page.route('**/api/schedules/term-setup/next', route => route.fulfill({ json: {
    startDate: '2026-09-07', endDate: '2026-09-20', calendarWeeks: 2, holidays: 0,
    slots: writes.length, enabledSlots: writes.length, classrooms: 1, cohorts: 2, missingPlans: 1,
    courses: 0, drafts: 0, published: 0, missingTeachers: 0, unscheduled: 0, rounds: 0, emptyRounds: 0, openRounds: 0,
  } }))
  await page.route('**/api/schedules/term-setup/next/copy-slots/spring', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/base-data/terms')
  await page.getByRole('button', { name: '学期初始化' }).click()
  const dialog = page.getByRole('dialog', { name: '学期初始化' })
  await dialog.locator('.el-select').first().click()
  await page.getByRole('option', { name: '秋季学期' }).click()
  await expect(page.getByRole('option', { name: '秋季学期' })).toBeHidden()
  await dialog.locator('.el-select').last().click()
  await page.getByRole('option', { name: '春季学期' }).click()
  await expect(dialog).toContainText('晨课')
  await dialog.getByRole('button', { name: '复制节次' }).click()
  expect(writes).toHaveLength(0)
  await page.locator('.el-message-box .el-button--primary').click()
  await expect(dialog).toContainText('启用节次 1 / 1')
  expect(writes).toEqual([slots])
  await dialog.getByRole('button', { name: '核对校历' }).click()
  await expect(page).toHaveURL(/academic-calendar.*academicTermId=next/)
  await page.goBack()
  await expect(dialog).toContainText('启用节次 1 / 1')
  await expect(dialog.getByRole('button', { name: '复制节次' })).toHaveCount(0)
})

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
  await expect(blocks.first()).toHaveCSS('grid-row-start', '2')
  await expect(blocks.first()).toHaveCSS('grid-row-end', 'span 2')
  await page.getByText('日视图', { exact: true }).click()
  const daily = page.locator('.day-course-block')
  await expect(daily).toHaveCount(3)
  await expect(daily.first()).toHaveCSS('grid-row-start', '1')
  await expect(daily.first()).toHaveCSS('grid-row-end', 'span 2')
  await expect(daily.first()).toHaveCSS('grid-column-start', '2')
  const panel = page.locator('.batch-export-panel')
  await panel.getByRole('button', { name: '全选筛选结果' }).click()
  await panel.getByRole('button', { name: '批量导出 Excel' }).click()
  await expect.poll(() => exports).toEqual([{
    resourceType: 'Class', resourceIds: ['A', 'B'], academicTermId: 'spring', schedulePlanId: 'v1',
  }])
  await page.locator('.resource-type-tabs label').nth(1).click()
  await expect(panel.getByRole('button', { name: '批量导出 PDF' })).toBeDisabled()
})

test('only the selected term can populate and save schedule settings', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/schedules/'
  const { promise: pending, resolve: release } = Promise.withResolvers<void>()
  const writes: unknown[] = []
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [term, { id: 'fall', name: '秋季学期' }] }))
  await page.route(root + 'plans?*', route => route.fulfill({ json: [] }))
  await page.route(root + 'time-slots/fall', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.route(root + 'optimization-settings?*', async route => {
    const spring = route.request().url().includes('academicTermId=spring')
    if (spring) await pending
    await route.fulfill({ json: { teacherSameDayWeight: spring ? 40 : 77 } })
  })
  await page.route(root + 'optimization-settings/fall', route => {
    const payload = route.request().postDataJSON()
    writes.push(payload)
    return route.fulfill({ json: payload })
  })
  const first = page.waitForRequest('**/optimization-settings?academicTermId=spring')
  await page.goto('/schedules')
  await first
  const drawer = page.locator('.schedule-settings-drawer')
  try {
    await page.locator('.schedule-toolbar .el-select').click()
    await page.getByRole('option', { name: /秋季学期/ }).click()
    await page.getByRole('button', { name: '排课规则与作息' }).click()
    await drawer.getByRole('tab', { name: '自动排课优化' }).click()
    await expect(drawer.locator('.optimization-form input').first()).toHaveValue('77')
  } finally {
    release()
  }
  await drawer.getByRole('button', { name: '保存优化策略' }).click()
  await expect.poll(() => writes).toEqual([expect.objectContaining({ teacherSameDayWeight: 77 })])
  await drawer.getByRole('tab', { name: '上课时间表' }).click()
  await drawer.getByRole('button', { name: '载入常用作息' }).click()
  await drawer.getByRole('button', { name: '保存时间表' }).click()
  await expect.poll(() => writes).toHaveLength(2)
  expect(writes[1]).toHaveLength(10)
  expect(writes[1]).toContainEqual(expect.objectContaining({ periodNumber: 1, startsAt: '08:00' }))
})

test('publication requires confirmation and isolates progress by plan', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/schedules/'
  const plans = ['one', 'two'].map(id => ({ id, name: id, version: id, status: 'Draft', entries: [] }))
  const writes: string[] = []
  const { promise: pending, resolve: release } = Promise.withResolvers<void>()
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [term] }))
  await page.route(root + 'plans?*', route => route.fulfill({ json: plans }))
  for (const plan of plans) {
    await page.route(root + 'plans/' + plan.id, route => route.fulfill({ json: plan }))
  }
  await page.route(root + 'plans/*/auto-schedule-job', route => route.fulfill({ status: 204 }))
  await page.route(root + 'plans/*/publish-job', route => route.fulfill({ status: 204 }))
  await page.route(root + 'plans/*/publish', route => {
    writes.push(new URL(route.request().url()).pathname)
    return route.fulfill({ json: { id: 'job', status: 'Queued' } })
  })
  await page.route(root + 'publish-jobs/job', async route => {
    await pending
    await route.fulfill({ json: { id: 'job', status: 'Failed', errorMessage: 'Old plan' } })
  })
  await page.goto('/schedules')
  const publish = page.getByRole('button', { name: '发布课表', exact: true })
  const box = page.locator('.el-message-box')
  await publish.click()
  await box.getByRole('button', { name: '取消' }).click()
  expect(writes).toEqual([])
  await publish.click()
  const poll = page.waitForRequest(root + 'publish-jobs/job')
  await box.getByRole('button', { name: '检查并发布' }).click()
  await poll
  const finished = page.waitForResponse(root + 'publish-jobs/job')
  try {
    await expect(page.locator('.auto-schedule-progress.is-queued')).toBeVisible()
    await page.locator('.schedule-version-strip button').last().click()
    await expect(page.locator('.schedule-version-strip .active')).toContainText('two')
  } finally {
    release()
  }
  await finished
  await expect(publish).toBeEnabled()
  await expect(page.locator('.auto-schedule-progress')).toHaveCount(0)
  expect(writes).toEqual(['/api/schedules/plans/one/publish'])
})

test('timetable queries once per resource and ignores a superseded class response', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/timetables/'
  const options = { classes: [{ id: 'class', name: 'A', code: 'A', grade: 2026 }], colleges: [], majors: [], terms: [term] }
  await page.route(root + 'options', route => route.fulfill({ json: options }))
  await page.route(root + 'management/options?*', route => route.fulfill({ json: {
    ...options, teachers: [{ id: 'teacher', teacherNumber: 'T', name: 'Teacher' }],
    campuses: [], buildings: [], classrooms: [], plans: [{ id: 'v1', status: 'Published', version: 'V1' }],
  } }))
  const gate = Promise.withResolvers<void>()
  const done = Promise.withResolvers<void>()
  const queries: string[] = []
  await page.route(root + 'management/query?*', async route => {
    const params = new URL(route.request().url()).searchParams
    const id = params.get('resourceId')
    queries.push(id + ':' + params.get('schedulePlanId'))
    if (id === 'class') await gate.promise
    try {
      await route.fulfill({ json: {
        term: { ...term, startDate: '2024-01-01', endDate: '2024-02-01' }, subject: { name: id },
        slots: [], examEntries: [], experimentEntries: [], flexibleCourses: [],
        entries: [{ id, dayOfWeek: 1, startPeriod: 1, periodCount: 2, courseName: 'Course ' + id,
          startWeek: 1, endWeek: 4, weekPattern: 'All', teacherNames: [] }],
      } })
    } finally {
      if (id === 'class') done.resolve()
    }
  })
  await page.goto('/class-timetable')
  await expect.poll(() => queries).toEqual(['class:v1'])
  await page.locator('.resource-type-tabs label').nth(1).click()
  await expect(page.locator('.course-block')).toContainText('Course teacher')
  gate.resolve()
  await done.promise
  await page.waitForLoadState('networkidle')
  await expect(page.locator('.course-block')).toContainText('Course teacher')
  expect(queries).toEqual(['class:v1', 'teacher:v1'])
})

test('overview sorts exams by date and retains flexible courses', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/timetables/options', route => route.fulfill({ json: { terms: [term], classes: [], colleges: [], majors: [] } }))
  await page.route('**/api/timetables/mine?*', route => route.fulfill({ json: {
    term: { ...term, startDate: '2026-03-02', totalWeeks: 16 }, subject: { name: 'Design' },
    entries: [], slots: [], experimentEntries: [],
    flexibleCourses: [{ id: 'studio', courseName: 'Studio', teacherNames: ['Lee'], startWeek: 1, endWeek: 4, weeklyHours: 2, totalHours: 8 }],
    examEntries: ['2026-03-16', '2026-03-09'].map(examDate => ({
      id: examDate, courseName: examDate, examDate, dayOfWeek: 1, startPeriod: 1, periodCount: 2, teacherNames: [],
    })),
  } }))
  await page.goto('/my-timetable')
  await page.locator('.timetable-toolbar .el-radio-button').first().click()
  await expect(page.locator('.exam-summary strong')).toHaveText(['2026-03-09', '2026-03-16'])
  await expect(page.locator('.flexible-course-list')).toContainText('Studio')
})

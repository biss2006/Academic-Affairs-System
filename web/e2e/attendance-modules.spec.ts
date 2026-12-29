import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('student opens an expired check-in link without submitting', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/attendance/check-in-info?token=expired', route => route.fulfill({ json: {
    courseName: '设计基础', isOpen: false, checkInEndsAt: '2020-01-01T09:00:00',
  } }))
  await page.goto('/my-attendance?token=expired')
  const ticket = page.locator('.scan-ticket')
  await expect(ticket).toContainText('设计基础')
  await expect(ticket.locator('button')).toBeDisabled()
  await expect(ticket.locator('.ticket-time b')).toContainText('结束')
})

test('teacher loads sheets for the selected teaching task', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  await page.route('**/api/attendance/my-tasks*', route => route.fulfill({ json: {
    items: [{ id: 'design', courseName: '设计基础', taskNumber: 'A1' }], total: 1,
  } }))
  await page.route('**/api/attendance/sheets*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const request = page.waitForRequest('**/api/attendance/sheets*')
  await page.goto('/teacher-attendance')
  expect(new URL((await request).url()).searchParams.get('teachingTaskId')).toBe('design')
  await expect(page.getByText('设计基础', { exact: true }).first()).toBeVisible()
})

test('teacher filters statistics and closes a rotating check-in code', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  await page.clock.install()
  const course = { id: 'design', courseName: 'Design', taskNumber: 'A1' }
  const sheet = { ...course, id: 'one', name: 'Session A', attendanceDate: '2026-03-10',
    status: 'Draft', checkInMethod: 'QrCode', records: [],
    checkInStartsAt: '2020-01-01T00:00:00Z', checkInEndsAt: '2099-01-01T00:00:00Z' }
  await page.route('**/attendance/my-tasks*', route => route.fulfill({ json: { items: [course], total: 1 } }))
  await page.route('**/attendance/sheets?*', route => route.fulfill({ json: { items: [sheet], total: 1 } }))
  await page.route('**/attendance/sheets/one', route => route.fulfill({ json: { sheet, canEdit: true } }))
  let requests = 0
  await page.route('**/attendance/sheets/one/qr-challenge', route => route.fulfill({ json: {
    token: 'mock-' + ++requests, expiresAt: '2099-01-01T00:00:00Z',
  } }))
  await page.route('**/attendance/tasks/design/statistics', route => route.fulfill({ json: {
    course, summary: { overallAttendanceRate: 50, studentCount: 2, submittedSheetCount: 1, recordCount: 2 },
    students: ['Alex', 'Blair'].map((studentName, i) => ({ studentName, studentNumber: '00' + i, className: 'A', attendanceRate: i * 100 })),
    statusDistribution: [{ status: 'Absent', count: 1 }, { status: 'Present', count: 1 }],
    sessions: [{ attendanceDate: '2026-03-10', attendanceRate: 50 }],
  } }))
  await page.goto('/teacher-attendance')
  await page.getByText('Session A', { exact: false }).first().click()
  await page.getByRole('button', { name: '显示签到码' }).click()
  const dialog = page.getByRole('dialog')
  const image = dialog.locator('img')
  await expect(image).toHaveAttribute('src', /^data:image/)
  const first = await image.getAttribute('src')
  await page.clock.fastForward(11_000)
  await expect.poll(() => image.getAttribute('src')).not.toBe(first)
  await dialog.getByRole('button', { name: '完成' }).click()
  await expect(dialog).toBeHidden()
  await page.clock.fastForward(22_000)
  await page.locator('.mode-switch').getByText('课程统计').click()
  await expect(page.locator('.statistics-chart canvas')).toHaveCount(2)
  await expect(page.locator('.rate-signal')).toContainText('50.0%')
  await page.locator('.student-filters input').first().fill('Blair')
  await expect(page.locator('.student-statistics')).not.toContainText('Alex')
  await expect(page.locator('.student-statistics')).toContainText('Blair')
  await page.locator('.mode-switch').getByText('点名记录').click()
  await expect(page.locator('.statistics-chart')).toHaveCount(0)
  expect(requests).toBe(2)
})

test('a late location result cannot populate a new attendance sheet', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'geolocation', { value: {
      getCurrentPosition(success: PositionCallback) {
        window.addEventListener('mock-position', () => success({
          coords: { latitude: 30, longitude: 120, accuracy: 3 },
        } as GeolocationPosition), { once: true })
      },
    } })
  })
  await page.route('**/api/attendance/my-tasks*', route => route.fulfill({ json: {
    items: [{ id: 'design', courseName: '设计基础', taskNumber: 'A1', status: 'Published' }], total: 1,
  } }))
  await page.route('**/api/attendance/sheets*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.goto('/teacher-attendance')
  const open = page.getByRole('button', { name: '新建考勤表' })
  const location = page.locator('.method-options button').filter({ hasText: '定位签到' })
  const capture = page.locator('.location-anchor button')
  await open.click()
  await location.click()
  await capture.click()
  await expect(capture).toHaveClass(/is-loading/)
  await page.locator('.el-dialog:visible .el-dialog__footer button').first().click()
  await expect(location).toBeHidden()
  await open.click()
  await location.click()
  await page.evaluate(() => window.dispatchEvent(new Event('mock-position')))
  await expect(capture).not.toHaveClass(/is-loading/)
  await expect(capture).toContainText('获取位置')
})

test('bulk attendance counts mixed status formats and preserves notes when saving', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  const course = { id: 'design', courseName: 'Design', taskNumber: 'A1' }
  const sheet = { id: 'one', name: 'Roll call', attendanceDate: '2026-03-10', status: 'Draft',
    checkInMethod: 'Manual', records: [
      { studentId: 'a', status: 1, notes: 'keep' },
      { studentId: 'b', status: 'Late', notes: '' },
    ] }
  await page.route('**/attendance/my-tasks*', route => route.fulfill({ json: { items: [course], total: 1 } }))
  await page.route('**/attendance/sheets?*', route => route.fulfill({ json: { items: [sheet], total: 1 } }))
  await page.route('**/attendance/sheets/one', route => route.fulfill({ json: { sheet, canEdit: true } }))
  const writes: unknown[] = []
  await page.route('**/attendance/sheets/one/records', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/teacher-attendance')
  await page.getByText('Roll call').first().click()
  const summary = page.locator('.batch-row small')
  await expect(summary).toContainText('出勤 1 · 缺勤 0 · 迟到 1')
  await page.getByRole('button', { name: '全部缺勤' }).click()
  await expect(summary).toContainText('出勤 0 · 缺勤 2 · 迟到 0')
  await page.getByRole('button', { name: /^保\s*存$/ }).click()
  await expect.poll(() => writes).toEqual([{ records: sheet.records.map(record => ({ ...record, status: 'Absent' })) }])
})

test('a late sheet response cannot replace the current roll call', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  const sheets = ['Earlier', 'Current'].map(id => ({
    id, name: id, attendanceDate: '2026-03-10', status: 'Draft', checkInMethod: 'Manual', records: [],
  }))
  await page.route('**/attendance/my-tasks*', route => route.fulfill({ json: {
    items: [{ id: 'design', courseName: 'Design' }], total: 1,
  } }))
  await page.route('**/attendance/sheets?*', route => route.fulfill({ json: { items: sheets, total: 2 } }))
  let release!: () => void
  const delayed = new Promise<void>(resolve => { release = resolve })
  await page.route('**/attendance/sheets/Earlier', async route => {
    await delayed
    await route.fulfill({ json: { sheet: sheets[0], canEdit: true } })
  })
  await page.route('**/attendance/sheets/Current', route => route.fulfill({ json: { sheet: sheets[1], canEdit: true } }))
  await page.goto('/teacher-attendance')
  const list = page.locator('.attendance-sheet-list')
  const first = page.waitForRequest('**/attendance/sheets/Earlier')
  await list.getByText('Earlier').click()
  await first
  await list.getByText('Current').click()
  const panel = page.locator('.attendance-panel')
  await expect(panel).toContainText('Current')
  const response = page.waitForResponse('**/attendance/sheets/Earlier')
  release()
  await (await response).finished()
  await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))))
  await expect(panel).toContainText('Current')
})

test('student archive groups sessions and refreshes after an appeal', async ({ page }) => {
  await moduleSession(page, 'Student')
  const submissions: unknown[] = []
  await page.route('**/attendance/my-records', route => route.fulfill({ json:
    ['Present', 'Absent'].map(status => ({
      status, attendanceSheetId: status, sheetName: status, attendanceDate: '2026-03-10',
      teachingTaskId: 'design', courseName: 'Design', teacherNames: ['Lee'],
      appealStatus: status === 'Absent' && submissions.length ? 'Pending' : 'None',
    })),
  }))
  await page.route('**/attendance/records/appeal', route => {
    submissions.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/my-attendance')
  await expect(page.locator('.course-record')).toHaveCount(1)
  await expect(page.locator('.course-rate')).toContainText('50.0%')
  const appeal = page.locator('.session-row button')
  await appeal.click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('textarea').fill('Correction')
  await dialog.locator('.el-dialog__footer button').last().click()
  await expect(appeal).toHaveCount(0)
  expect(submissions).toEqual([{ attendanceSheetId: 'Absent', reason: 'Correction' }])
})

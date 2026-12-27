import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

for (const [path, title] of [['exams', '新建考试计划'], ['makeup-exams', '新建补考计划']]) {
  test(path + ' creates a plan for the current term', async ({ page }) => {
    await moduleSession(page, 'SuperAdmin', 'mingxu.examinations')
    await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'spring', name: '春季', isCurrent: true }] }))
    await page.route('**/api/personnel/teachers*', route => route.fulfill({ json: { items: [] } }))
    const writes: unknown[] = []
    await page.route('**/api/' + path + '/plans', route => {
      if (route.request().method() === 'POST') writes.push(route.request().postDataJSON())
      return route.fulfill({ json: [] })
    })
    await page.goto('/' + path)
    await page.getByRole('button', { name: title }).click()
    const dialog = page.getByRole('dialog', { name: title })
    await dialog.locator('.el-input input').first().fill('春季计划')
    await dialog.locator('.el-dialog__footer .el-button--primary').click()
    await expect.poll(() => writes).toEqual([{ academicTermId: 'spring', name: '春季计划', notes: '' }])
  })
}

test('student sees best scores and graded history for other exams', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.examinations')
  await page.route('**/api/other-exams/mine', route => route.fulfill({ json: {
    best: [{ examName: '综合', metricKind: 'Score', score: 95, maxScore: 100 }],
    history: [{ examName: '听力', metricKind: 2, level: 'B2' }],
  } }))
  await page.goto('/other-exams')
  await expect(page.locator('.best-value')).toHaveText('95 / 100')
  await expect(page.locator('.history-board')).toContainText('B2')
})

for (const path of ['exams', 'makeup-exams']) {
  test(path + ' retains the assigned invigilator and room when editing a session', async ({ page }) => {
    await moduleSession(page, 'SuperAdmin', 'mingxu.examinations')
    await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
    const root = '**/api/' + path + '/plans'
    const session = { id: 'session', teachingTaskId: 'task', examDate: '2026-06-20', startPeriod: 1, periodCount: 2,
      invigilatorIds: ['teacher'], invigilatorNames: ['监考老师'], requiredInvigilatorCount: 1, classroomId: 'room',
      courseName: '考试课程', startsAt: '2026-06-20T00:00:00Z', endsAt: '2026-06-20T02:00:00Z' }
    const plan = { id: 'plan', academicTermId: 'term', name: '期末', status: 'Draft', sessions: [session],
      scheduledTeachingTaskIds: ['task'], totalSessionCount: 1, filteredSessionCount: 1, sessionPage: 1, sessionPageSize: 20 }
    await page.route('**/api/personnel/teachers*', route => route.fulfill({ json: { items: [] } }))
    await page.route('**/api/teaching-tasks/options*', route => route.fulfill({ json: [{ id: 'task', courseName: '考试课程' }] }))
    await page.route(root, route => route.fulfill({ json: [plan] }))
    await page.route(root + '/plan*', route => route.fulfill({ json: plan }))
    const writes: unknown[] = []
    await page.route(root + '/plan/sessions/session', route => {
      writes.push(route.request().postDataJSON())
      return route.fulfill({ status: 204 })
    })
    await page.goto('/' + path)
    await page.getByRole('button', { name: '编辑', exact: true }).first().click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('监考老师')
    await dialog.locator('.el-dialog__footer .el-button--primary').click()
    await expect.poll(() => writes).toEqual([expect.objectContaining({
      invigilatorIds: ['teacher'], classroomId: 'room', teachingTaskId: 'task',
    })])
  })
}

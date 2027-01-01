import { expect, test, type Page } from '@playwright/test'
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
    await mockExamPlan(page, path)
    const root = '**/api/' + path + '/plans'
    const writes: unknown[] = []
    await page.route(root + '/plan/sessions/session', route => {
      writes.push(route.request().postDataJSON())
      return route.fulfill({ status: 204 })
    })
    await page.route('**/api/' + path + '/sessions/session/roster', route => route.fulfill({ json: {
      students: [{ studentNumber: 'S01', name: 'Alex', buildingName: 'North', classroomName: '101', makeupScore: 0 }],
    } }))
    await page.goto('/' + path)
    await page.getByRole('button', { name: '考生名单' }).first().click()
    const roster = page.locator('.el-drawer:visible')
    await expect(roster).toContainText('Alex')
    if (path === 'exams') await expect(roster).toContainText('North')
    else await expect(roster.getByText('0', { exact: true })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(roster).toBeHidden()
    await page.getByRole('button', { name: '编辑', exact: true }).first().click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('监考老师')
    await dialog.locator('.el-dialog__footer .el-button--primary').click()
    await expect.poll(() => writes).toEqual([expect.objectContaining({
      invigilatorIds: ['teacher'], classroomId: 'room', teachingTaskId: 'task',
    })])
  })
}

test('makeup score entry keeps zero and skips blank grades', async ({ page }) => {
  await moduleSession(page, 'Teacher', 'mingxu.examinations')
  await page.route('**/api/makeup-exams/my-teaching-sessions', route => route.fulfill({ json: [{
    id: 'session', courseName: 'Studio', examDate: '2026-06-20', startPeriod: 1, periodCount: 2,
    enrolledCount: 2, gradedCount: 1, enrollments: [
      { studentId: 'a', name: 'Alex', makeupScore: 0 },
      { studentId: 'b', name: 'Blair', makeupScore: null },
    ],
  }] }))
  const writes: unknown[] = []
  await page.route('**/api/makeup-exams/sessions/session/scores', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/makeup-exams')
  await page.getByRole('button', { name: '录入成绩' }).click()
  await page.getByRole('dialog').getByRole('button', { name: '保存成绩' }).click()
  await expect.poll(() => writes).toEqual([[{ studentId: 'a', score: 0 }]])
})

async function mockExamPlan(page: Page, path: string, includeAlternatives = false) {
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
  const plans = includeAlternatives
    ? [plan, { ...plan, id: 'slow', name: '较早计划' }, { ...plan, id: 'latest', name: '最新计划' }]
    : [plan]
  await page.route(root, route => route.fulfill({ json: plans }))
  if (includeAlternatives) {
    for (const item of plans.slice(1)) {
      await page.route(root + '/' + item.id + '*', route => route.fulfill({ json: item }))
    }
  }
  await page.route(root + '/plan*', route => route.fulfill({ json: plan }))
}

test('exam sign-in export trims the filter and sends the active plan', async ({ page }) => {
  await mockExamPlan(page, 'exams')
  const writes: unknown[] = []
  await page.route('**/api/exams/plans/plan/sign-in-export', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { jobId: 'export', status: 'Queued', message: 'Queued' } })
  })
  await page.goto('/exams')
  await page.getByRole('button', { name: '导出考场签名单' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-form-item').last().locator('input').fill('  Studio  ')
  await dialog.getByRole('button', { name: '开始导出' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ keyword: 'Studio' }])
})

test('makeup enrollment sends only the selected eligible student', async ({ page }) => {
  await mockExamPlan(page, 'makeup-exams')
  const writes: unknown[] = []
  await page.route('**/api/makeup-exams/eligible-students?teachingTaskId=task', route => route.fulfill({
    json: ['Alex', 'Blair'].map(name => ({ studentId: name, name, reason: 1, totalScore: 50 })),
  }))
  await page.route('**/api/makeup-exams/sessions/session/enroll', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/makeup-exams')
  await page.getByRole('button', { name: '登记考生' }).first().click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: '查询补考资格' }).click()
  await dialog.locator('tbody tr').filter({ hasText: 'Blair' }).locator('.el-checkbox').click()
  await dialog.locator('.el-dialog__footer .el-button--primary').click()
  await expect.poll(() => writes).toEqual([{ studentIds: ['Blair'] }])
})

for (const path of ['exams', 'makeup-exams']) {
  test(path + ' keeps the newest plan when the previous response arrives late', async ({ page }) => {
    await mockExamPlan(page, path, true)
    const slow = '**/api/' + path + '/plans/slow*'
    let release = () => {}
    const gate = new Promise<void>(resolve => { release = resolve })
    await page.route(slow, async route => {
      await gate
      await route.fallback()
    })
    await page.goto('/' + path)
    const heading = page.locator('h3').filter({ hasText: /^(期末|最新计划|较早计划)$/ })
    await expect(heading).toHaveText('期末')
    const pending = page.waitForRequest(slow)
    await page.getByText('较早计划', { exact: true }).click()
    await pending
    await page.getByText('最新计划', { exact: true }).click()
    await expect(heading).toHaveText('最新计划')
    const late = page.waitForResponse(slow)
    release()
    await (await late).finished()
    await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))))
    await expect(heading).toHaveText('最新计划')
  })
}

for (const path of ['exams', 'makeup-exams']) {
  test(path + ' ignores a queued job returned after switching plans', async ({ page }) => {
    await mockExamPlan(page, path, true)
    const submission = '**/api/' + path + '/plans/plan/auto-arrange'
    let release = () => {}
    const gate = new Promise<void>(resolve => { release = resolve })
    await page.route(submission, async route => {
      await gate
      await route.fulfill({ json: { jobId: 'old-job', status: 'Queued', message: '旧计划已排队' } })
    })
    await page.goto('/' + path)
    const arrange = page.getByRole('button', { name: '一键分配考场', exact: true })
    await arrange.click()
    const request = page.waitForRequest(submission)
    await page.getByRole('button', { name: '开始分配' }).click()
    await request
    await page.getByText('最新计划', { exact: true }).click()
    await expect(page.locator('h3').filter({ hasText: '最新计划' })).toBeVisible()
    const pending = page.waitForResponse(submission)
    release()
    await (await pending).finished()
    await expect(arrange).toBeEnabled()
    await expect(page.getByText('旧计划已排队')).toHaveCount(0)
  })
}

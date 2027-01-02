import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

test('counselor records a follow-up against the opened case', async ({ page }) => {
  await moduleSession(page, 'Counselor', 'mingxu.student-services')
  const item = { id: 'case', studentName: '学生甲', status: 1, entries: [] }
  const saves: unknown[] = []
  await page.route('**/api/warnings/records*', route => route.fulfill({ json: { items: [] } }))
  await page.route('**/api/warnings/records/filter-options*', route => route.fulfill({ json: {
    grades: [], colleges: [], majors: [], classes: [],
  } }))
  await page.route('**/api/warnings/risk-cases?*', route => route.fulfill({ json: { items: [item], total: 1 } }))
  await page.route('**/api/warnings/risk-cases/case', route => route.fulfill({ json: item }))
  await page.route('**/api/warnings/risk-cases/case/entries', route => {
    saves.push(route.request().postDataJSON())
    return route.fulfill({ json: {} })
  })
  await page.goto('/warnings')
  const hint = page.locator('.risk-head p')
  await expect(hint).toContainText('学生本人')
  await switchLanguage(page, true)
  await expect(hint).toContainText('The student, their assigned counselor')
  await switchLanguage(page, false)
  await expect(hint).toContainText('全文及记录人')
  await page.locator('.risk-tasks .el-table button').first().click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('textarea').fill('制定复习计划')
  await dialog.getByRole('button', { name: '保存记录' }).click()
  await expect.poll(() => saves).toEqual([{ type: 1, content: '制定复习计划', occurredAt: null }])
})

test('teaching checks preserve notes after recheck and render on a phone', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'spring', name: '春季', isCurrent: true }] }))
  await page.route('**/api/teaching-monitoring?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const writes: unknown[] = []
  const item = { taskId: 'task', taskNumber: 'MON-001', courseName: '测试课程', collegeName: '学院',
    kind: 'Schedule', urgent: true, students: 12, capacity: 20 }
  await page.route('**/api/teaching-monitoring/issues?*', route => {
    const query = new URL(route.request().url()).searchParams
    expect(query.get('academicTermId')).toBe('spring')
    if (query.get('history') === 'true') return route.fulfill({ json: { total: 1, items: [
      { ...item, id: 'note', content: '正在安排教室', createdAt: '2027-01-01T01:00:00Z' },
    ] } })
    return route.fulfill({ json: writes.length ? { total: 0, counts: {}, items: [] }
      : { total: 1, counts: { Schedule: 1 }, items: [item] } })
  })
  await page.route('**/api/teaching-monitoring/issues/task/notes', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/teaching-monitoring')
  await page.getByRole('button', { name: '教学运行异常检测' }).click()
  const dialog = page.getByRole('dialog').first()
  await expect(dialog.locator('article')).toContainText('缺少已发布课表')
  expect(await dialog.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBeTruthy()
  await dialog.getByRole('button', { name: '记录跟进' }).click()
  await page.locator('.el-dialog textarea:visible').fill('正在安排教室')
  await page.getByRole('button', { name: '保存记录' }).click()
  await expect(dialog).toContainText('当前范围未检测到异常')
  expect(writes).toEqual([expect.objectContaining({ kind: 'Schedule', content: '正在安排教室' })])
  await dialog.getByText('处理记录', { exact: true }).click()
  await expect(dialog).toContainText('正在安排教室')
})

test('teaching issue labels follow the language and open the correct task filter', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'spring', name: '春季', isCurrent: true }] }))
  await page.route('**/api/teaching-monitoring?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.route('**/api/teaching-monitoring/issues?*', route => route.fulfill({ json: {
    total: 1, counts: { Teacher: 1 }, items: [{ taskId: 'task', taskNumber: 'MON-003', courseName: '课程',
      kind: 'Teacher', urgent: true, students: 10, capacity: 30 }],
  } }))
  await page.route('**/api/teaching-tasks?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.goto('/teaching-monitoring')
  await switchLanguage(page, true)
  await page.getByRole('button', { name: 'Teaching operations checks' }).click()
  await expect(page.getByRole('dialog').locator('article')).toContainText('No teacher assigned')
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await switchLanguage(page, false)
  await page.getByRole('button', { name: '教学运行异常检测' }).click()
  await expect(page.getByRole('dialog').locator('article')).toContainText('未安排教师')
  const request = page.waitForRequest('**/api/teaching-tasks?*')
  await page.getByRole('button', { name: '前往业务页' }).click()
  const query = new URL((await request).url()).searchParams
  expect(query.get('academicTermId')).toBe('spring')
  expect(query.get('keyword')).toBe('MON-003')
})

test('monitoring saves the cooldown against the displayed term', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'spring', name: '春季', isCurrent: true }] }))
  await page.route('**/api/teaching-monitoring?*', route => route.fulfill({ json: { items: [], setting: {
    gradeDeadline: '2027-05-20T10:00', experimentGradeDeadline: '2027-05-21T10:00', reminderCooldownHours: 12,
  } } }))
  const saves: unknown[] = []
  await page.route('**/api/teaching-monitoring/settings/spring', route => {
    saves.push(route.request().postDataJSON())
    return route.fulfill({ json: {} })
  })
  await page.goto('/teaching-monitoring')
  await page.getByRole('button', { name: '截止时间' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('spinbutton').press('ArrowUp')
  await dialog.locator('.el-dialog__footer .el-button--primary').click()
  await expect.poll(() => saves).toEqual([expect.objectContaining({ reminderCooldownHours: 13 })])
})

test('monitoring export keeps the attention filter and teacher keyword', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'spring', name: '春季', isCurrent: true }] }))
  await page.route('**/api/teaching-monitoring?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.route('**/api/teaching-monitoring/export-columns', route => route.fulfill({ json: ['学期', '教师'] }))
  await page.route('**/api/teaching-monitoring/export?*', route => route.fulfill({ body: 'test' }))
  await page.goto('/teaching-monitoring')
  await page.locator('.filter-panel .el-input input').last().fill(' T-MON ')
  await page.getByText('仅看需跟进', { exact: true }).click()
  await page.locator('.page-actions').getByRole('button', { name: '导出' }).click()
  const exported = page.waitForRequest(request => request.url().includes('/teaching-monitoring/export?'))
  await page.getByRole('dialog').locator('.el-dialog__footer .el-button--primary').click()
  const params = new URL((await exported).url()).searchParams
  expect(params.get('attentionOnly')).toBe('true')
  expect(params.get('keyword')).toBe('T-MON')
  expect(params.get('academicTermId')).toBe('spring')
})

test('student sees their own support note and recorder without editing controls', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.student-services')
  await page.route('**/api/warnings/my-risk-cases', route => route.fulfill({ json: [{
    id: 'own-case', status: 2, followUpDueDate: '2027-01-10', reviewDate: null,
    entries: [{ id: 'note', type: 2, content: '已安排课程辅导', recordedByName: '辅导员甲', occurredAt: '2027-01-01T00:00:00Z' }],
  }] }))
  await page.goto('/warnings')
  const progress = page.locator('.my-risk-progress')
  await expect(progress).toContainText('已安排课程辅导')
  await expect(progress).toContainText('辅导员甲')
  await expect(page.locator('.risk-tasks')).toHaveCount(0)
})

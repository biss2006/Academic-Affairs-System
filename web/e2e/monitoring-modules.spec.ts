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

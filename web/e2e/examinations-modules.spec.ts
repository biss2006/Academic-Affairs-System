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

import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('administrator edits the analytics refresh interval in minutes', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.statistics')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/grade-analytics/teaching-classes*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const saves: unknown[] = []
  await page.route('**/api/grade-analytics/refresh-schedule', route => {
    if (route.request().method() === 'PUT') saves.push(route.request().postDataJSON())
    return route.fulfill({ json: { isEnabled: true, intervalSeconds: 600, batchSize: 150 } })
  })
  await page.goto('/grade-analytics')
  await page.getByRole('button', { name: '定时刷新设置' }).click()
  const dialog = page.getByRole('dialog')
  const minutes = dialog.getByRole('spinbutton').first()
  await expect(minutes).toHaveValue('10')
  await minutes.press('ArrowUp')
  await dialog.getByRole('button', { name: '保存设置' }).click()
  await expect.poll(() => saves).toEqual([{ isEnabled: true, intervalSeconds: 660, batchSize: 150 }])
})

test('student switches the course statistics comparison scope', async ({ page }) => {
  await moduleSession(page, 'Student')
  const stats = { studentCount: 25, highestScore: 95, lowestScore: 55, distribution: [] }
  await page.route('**/api/grades/sheets/demo/statistics', route => route.fulfill({ json: {
    courseName: '设计基础', class: { ...stats, averageScore: 80 }, university: { ...stats, averageScore: 75 },
  } }))
  await page.goto('/grades/demo/statistics')
  await expect(page.locator('.average-score strong')).toContainText('80')
  await page.locator('.scope-tabs button').last().click()
  await expect(page.locator('.average-score strong')).toContainText('75')
})

test('teacher renders all five charts and changes the historical metric', async ({ page }) => {
  await moduleSession(page, 'Teacher', 'mingxu.statistics')
  const task = { gradeSheetId: 'sheet', taskNumber: 'A1', courseName: '设计基础', teacherNames: ['教师甲'] }
  await page.route('**/api/grade-analytics/teaching-classes?*', route =>
    route.fulfill({ json: { items: [task], total: 1 } }))
  await page.route('**/api/grade-analytics/teaching-classes/sheet', route =>
    route.fulfill({ json: { ...task, universityDelta: {
      averageScoreDifference: -2, passRateDifference: 3, universityAverageScore: 94, universityPassRate: 97,
    }, summary: { studentCount: 2, scoreBands: [{ label: 'A', studentCount: 2 }] },
      history: [{ termName: '春季', courseAverageScore: 92, coursePassRate: 100 }] } }))
  await page.goto('/grade-analytics')
  await expect(page.locator('.chart canvas')).toHaveCount(5)
  await expect(page.locator('.benchmark-note .negative')).toContainText('-2.0')
  await page.locator('.history-heading label').last().click()
  await expect(page.locator('.history-heading input').last()).toBeChecked()
  await expect(page.locator('.chart canvas')).toHaveCount(5)
  await expect(page.getByRole('button', { name: '定时刷新设置' })).toHaveCount(0)
})

test('analytics keeps comment drafts and anonymity scoped to the course', async ({ page }) => {
  await moduleSession(page, 'Teacher', 'mingxu.statistics')
  const tasks = ['设计基础', '设计实践'].map((courseName, index) => ({
    gradeSheetId: String(index), courseId: 'course' + index, courseName, teacherNames: ['教师甲'],
  }))
  await page.route('**/api/grade-analytics/teaching-classes?*', route =>
    route.fulfill({ json: { items: tasks, total: 2 } }))
  for (const task of tasks) {
    await page.route('**/api/grade-analytics/teaching-classes/' + task.gradeSheetId, route =>
      route.fulfill({ json: { ...task, summary: { scoreBands: [] } } }))
  }
  await page.route('**/api/grade-analytics/courses/*/comments', route => route.fulfill({ json: { items: [] } }))
  await page.goto('/grade-analytics')
  const panel = page.locator('.analytics-comments')
  const draft = panel.locator('textarea')
  await draft.fill('第一门课程的建议')
  await panel.locator('.el-checkbox').click()
  await page.locator('.class-option').last().click()
  await expect(panel.locator('h3')).toContainText('设计实践')
  await expect(draft).toHaveValue('')
  await expect(panel.getByRole('checkbox')).not.toBeChecked()
  await page.locator('.class-option').first().click()
  await expect(panel.locator('h3')).toContainText('设计基础')
  await expect(draft).toHaveValue('第一门课程的建议')
  await expect(panel.getByRole('checkbox')).toBeChecked()
})

test('course overview selects a course and renders its teaching classes', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.statistics')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/grade-analytics/teaching-classes*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const summary = { courseId: 'demo', courseName: 'Algebra', studentCount: 10, calculatedAt: '2026-01-01' }
  await page.route('**/api/grade-analytics/courses?*', route => route.fulfill({ json: { items: [summary], total: 1 } }))
  await page.route('**/api/grade-analytics/courses/demo*', route => route.fulfill({
    json: { summary, distribution: [], terms: [], studentOrigins: [], teachingClasses: [{ taskNumber: 'ALG-001' }] },
  }))
  await page.goto('/grade-analytics')
  await page.locator('.analysis-mode label').last().click()
  await expect(page.locator('.class-option')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.locator('.teaching-class-detail')).toContainText('ALG-001')
})

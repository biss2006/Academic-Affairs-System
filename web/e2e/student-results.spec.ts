import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('fitness comparison skips missing results and still shows the reason', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.physical-fitness')
  const normal = { status: 'Normal', grade: 'Good', items: [], gradeLevel: 1, academicYear: '2026' }
  await page.route('**/api/physical-fitness/mine', route => route.fulfill({ json: { records: [
    { ...normal, id: 'new', testDate: '2026-04-01', totalScore: 82 },
    { ...normal, id: 'missed', testDate: '2026-03-01', status: 'Missing', specialReason: '请假缺测' },
    { ...normal, id: 'old', testDate: '2026-02-01', totalScore: 75 },
  ] } }))
  await page.goto('/physical-fitness')
  await expect(page.locator('.overview-tags .up')).toContainText('+7.0')
  await expect(page.locator('.student-card .special-note')).toContainText('请假缺测')
  await expect(page.locator('.compact-score strong')).toHaveText(['82.0', '75.0'])
})

test('experiment results distinguish zero points from a pending grade', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.experiments')
  await page.route('**/api/experiment-grades/mine', route => route.fulfill({ json: [{
    teachingTaskId: 'task', courseName: '实践课', publishedProjectCount: 2, experimentCourseScore: null,
    projects: [0, null].map((totalScore, i) => ({ projectName: 'Lab ' + i, totalScore, isPassed: false, items: [] })),
  }] }))
  await page.goto('/experiment-grades')
  await expect(page.locator('.course-score-seal strong')).toHaveText('—')
  await expect(page.locator('.project-total.is-failed')).toHaveText('0')
  await expect(page.locator('.project-total.is-pending')).toHaveText('—')
})

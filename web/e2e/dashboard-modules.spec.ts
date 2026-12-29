import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

const greeting = { title: 'Welcome', subtitle: 'Spring', narrative: 'Ready', insights: [] }

for (const role of ['SuperAdmin', 'Counselor']) {
  test(role + ' sees scoped tasks and teaching progress', async ({ page }) => {
    await moduleSession(page, role)
    await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
    await page.route('**/api/dashboard', route => route.fulfill({ json: {
      greeting, audience: { scopeName: 'North' }, pending: { gradeSheets: 3 },
      generatedAt: '2026-04-01T12:00:00Z',
      counts: { teachingTasks: 8, publishedTeachingTasks: 6, scheduledTeachingTasks: 3, students: 20,
        teachers: 3, courses: 4, courseEnrollments: 20, gradeSheets: 5, publishedGradeSheets: 1,
        submittedGradeSheets: 3, openCourseSelectionRounds: 0 },
    } }))
    await page.route('**/api/warnings/records*', route => route.fulfill({ json: [
      { id: 'one', studentName: 'Active', status: 1 }, { id: 'two', studentName: 'Closed', status: 2 },
    ] }))
    await page.goto('/dashboard')
    await expect(page.locator('.pending-brief strong')).toHaveText('3')
    await expect(page.locator('.readiness-list strong')).toHaveText(['75%', '50%', '20%'])
    if (role === 'Counselor') {
      await expect(page.locator('.counselor-risk-list b')).toHaveText(['Active'])
    } else {
      await expect(page.locator('.counselor-radar')).toHaveCount(0)
      await switchLanguage(page, true)
      await expect(page.locator('.readiness-list strong')).toHaveText(['75%', '50%', '20%'])
      await switchLanguage(page, false)
      await page.locator('.todo-list button').first().click()
      await expect(page).toHaveURL(/\/grades$/)
    }
  })
}

test('student retains recent grades when exam data is unavailable', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/dashboard/greeting', route => route.fulfill({ json: greeting }))
  await page.route('**/api/timetables/mine', route => route.fulfill({ json: { term: {}, entries: [], slots: [] } }))
  await page.route('**/api/notifications?*', route => route.fulfill({ json: { items: [], unreadCount: 0 } }))
  await page.route('**/api/exams/my-schedule', route => route.fulfill({ status: 503, json: {} }))
  await page.route('**/api/grades/student/transcript', route => route.fulfill({ json: { records: [
    { id: 'grade', courseName: 'Algebra', examStatus: 'Normal', totalScore: 89, publishedAt: '2026-04-01' },
  ] } }))
  await page.goto('/dashboard')
  await expect(page.locator('.recent-grades')).toContainText('Algebra')
  await expect(page.locator('.recent-grades strong')).toHaveText('89')
  await expect(page.locator('.student-overview .el-alert--warning')).toBeVisible()
  await expect(page.locator('.exam-panel .panel-empty')).toHaveCount(0)
})

test('teacher dashboard loads sheets for the current term', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  await page.route('**/api/dashboard', route => route.fulfill({ json: { greeting, currentTerm: { id: 'spring' } } }))
  await page.route('**/api/grades/sheets*', route => route.fulfill({ json: { items: [] } }))
  const request = page.waitForRequest('**/api/grades/sheets?*')
  await page.goto('/dashboard')
  expect(new URL((await request).url()).searchParams.get('academicTermId')).toBe('spring')
  await expect(page.locator('.cockpit-hero h2')).toHaveText('Welcome')
  await expect(page.locator('.admin-dashboard')).toHaveCount(0)
})

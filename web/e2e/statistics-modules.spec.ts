import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('student summary renders charts and switches to courses', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.statistics')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/statistics/*/summary*', route => route.fulfill({ json: {} }))
  await page.goto('/statistics')
  await expect(page.locator('#student-college-chart canvas')).toBeVisible()
  await page.getByRole('tab').nth(1).click()
  await expect(page.locator('#course-college-chart canvas')).toBeVisible()
})

test('event analytics reports disabled collection', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.statistics')
  await page.route('**/api/clickhouse-analytics/status', route => route.fulfill({ json: { enabled: false } }))
  await page.goto('/event-analytics')
  await expect(page.locator('.el-alert--warning').first()).toBeVisible()
})

test('student overview displays the published course count', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/grades/student/academic-overview', route => route.fulfill({ json: { courseCount: 17 } }))
  await page.goto('/academic-overview')
  await expect(page.locator('.overview-card h3').first()).toContainText('17')
})

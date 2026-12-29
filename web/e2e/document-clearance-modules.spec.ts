import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('public verification clears the previous document when the next code is unknown', async ({ page }) => {
  await page.route('**/api/official-documents/verify/*', route => route.fulfill({
    json: route.request().url().endsWith('/KNOWN')
      ? { found: true, valid: true, documentNumber: 'DOC-001', issuedAt: '2026-01-01' }
      : { found: false, valid: false },
  }))
  await page.goto('/verify/KNOWN')
  await expect(page.locator('.verify-result.valid')).toContainText('DOC-001')
  await page.locator('.verify-search input').fill('UNKNOWN')
  await page.locator('.verify-search button').click()
  await expect(page.locator('.verify-result.invalid')).toBeVisible()
  await expect(page.locator('.verify-result dl')).toHaveCount(0)
})

test('student clearance shows the assigned checklist', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.graduation')
  await page.route('**/api/graduation-clearance/my-clearance', route => route.fulfill({
    json: { name: 'Spring clearance', graduationYear: 2026, items: [] },
  }))
  await page.goto('/graduation-clearance')
  await expect(page.locator('.clearance-pass h3')).toHaveText('Spring clearance')
})

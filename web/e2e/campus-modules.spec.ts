import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('students see registration availability before applying', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.campus-services')
  await page.route('**/api/campus-registrations/projects', route => route.fulfill({ json: [{
    id: 'closed', name: 'Campus project', status: 'Published', feeAmount: 0, isAvailableNow: false,
    registrationStartsAt: '2025-01-01', registrationEndsAt: '2025-01-02', capacity: 10, confirmedCount: 10,
  }] }))
  await page.goto('/campus-registrations')
  const card = page.locator('.project-card').filter({ hasText: 'Campus project' })
  await expect(card.getByRole('button')).toBeDisabled()
})

test('wallet management displays the returned student and balance', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.campus-services')
  await page.route('**/api/campus-registrations/wallets/filter-options', route => route.fulfill({
    json: { colleges: [], majors: [], classes: [] },
  }))
  await page.route('**/api/campus-registrations/wallets/students*', route => route.fulfill({
    json: { items: [{ studentNumber: '00197', name: 'Sample', balance: 38.52 }], total: 1 },
  }))
  await page.goto('/campus-wallets')
  await expect(page.getByRole('row').filter({ hasText: '00197' })).toContainText('38.52')
})

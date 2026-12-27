import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('student opens an expired check-in link without submitting', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/attendance/check-in-info?token=expired', route => route.fulfill({ json: {
    courseName: '设计基础', isOpen: false, checkInEndsAt: '2020-01-01T09:00:00',
  } }))
  await page.goto('/my-attendance?token=expired')
  const ticket = page.locator('.scan-ticket')
  await expect(ticket).toContainText('设计基础')
  await expect(ticket.locator('button')).toBeDisabled()
  await expect(ticket.locator('.ticket-time b')).toContainText('结束')
})

test('teacher loads sheets for the selected teaching task', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  await page.route('**/api/attendance/my-tasks*', route => route.fulfill({ json: {
    items: [{ id: 'design', courseName: '设计基础', taskNumber: 'A1' }], total: 1,
  } }))
  await page.route('**/api/attendance/sheets*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const request = page.waitForRequest('**/api/attendance/sheets*')
  await page.goto('/teacher-attendance')
  expect(new URL((await request).url()).searchParams.get('teachingTaskId')).toBe('design')
  await expect(page.getByText('设计基础', { exact: true }).first()).toBeVisible()
})

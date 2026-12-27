import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('student registry submits student filters and renders matching rows', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const queries: URLSearchParams[] = []
  await page.route('**/api/personnel/students*', route => {
    const query = new URL(route.request().url()).searchParams
    queries.push(query)
    const items = query.get('keyword') === 'S2030' ? [{ id: 'student', studentNumber: 'S2030', name: '测试学生', status: 'Active' }] : []
    return route.fulfill({ json: { items, total: items.length } })
  })
  await page.goto('/students')
  const input = page.locator('.registry-intro').locator('..').locator('input.el-input__inner').first()
  await input.fill('S2030')
  await input.press('Enter')
  await expect(page.locator('.registry-number').first()).toHaveText('S2030')
  expect(queries.at(-1)?.get('page')).toBe('1')
  expect(queries.at(-1)?.has('teacherStatus')).toBe(false)
})

test('academic administrators only see the final status review action', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.student-services')
  await page.route('**/api/student-status-changes?*', route => route.fulfill({ json: {
    items: ['Submitted', 'CollegeApproved'].map(state => ({ id: state, state, studentNumber: state,
      type: 'Suspension', name: '测试学生', originalStatus: 'Active', targetStatus: 'Suspended' })),
    total: 2, actionableTotal: 1, finishedTotal: 0,
  } }))
  await page.goto('/student-status-changes')
  await expect(page.locator('article.actionable')).toHaveCount(1)
  await expect(page.locator('article.actionable')).toContainText('CollegeApproved')
  await expect(page.locator('article.actionable').getByRole('button', { name: '审核通过' })).toBeVisible()
})

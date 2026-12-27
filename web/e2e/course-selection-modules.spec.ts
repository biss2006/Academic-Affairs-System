import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('manager opens the offering roster and filters both lists', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/course-selections/'
  await page.route(root + 'configuration-options', route => route.fulfill({ json: { grades: [] } }))
  await page.route(root + 'rounds', route => route.fulfill({ json: [{ id: 'spring', name: '春季', status: 'Open' }] }))
  const offering = { id: 'lab', taskName: '实验课', teacherNames: [], classNames: [], capacity: 30, enrolledCount: 1 }
  await page.route(root + 'rounds/spring/offerings', route => route.fulfill({ json: [offering] }))
  const queries: URLSearchParams[] = []
  await page.route(root + 'offerings/lab/roster*', route => {
    queries.push(new URL(route.request().url()).searchParams)
    return route.fulfill({ json: { ...offering, students: [{ name: '李同学' }], waitlist: [{ name: '周同学' }] } })
  })
  await page.goto('/course-selections')
  await page.getByRole('button', { name: '名单管理' }).click()
  const drawer = page.locator('.el-drawer')
  await expect(drawer).toContainText('李同学')
  await expect(drawer).toContainText('周同学')
  await drawer.locator('.roster-filter .el-input input').first().fill(' 李 ')
  await drawer.locator('.roster-filter button').last().click()
  await expect.poll(() => queries.at(-1)?.get('keyword')).toBe('李')
  expect(queries.at(-1)?.get('studentPage')).toBe('1')
  expect(queries.at(-1)?.get('waitlistPage')).toBe('1')
})

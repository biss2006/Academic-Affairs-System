import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('course editor posts the selected college and enabled category', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/colleges', route => route.fulfill({ json: [{ id: 'art', name: '艺术学院' }] }))
  await page.route('**/api/base-data/course-categories', route => route.fulfill({ json: [{ id: 'design', name: '设计', isEnabled: true }] }))
  const saves: unknown[] = []
  await page.route('**/api/courses*', route => {
    if (route.request().method() === 'POST') saves.push(route.request().postDataJSON())
    return route.fulfill({ json: { items: [], total: 0 } })
  })
  await page.goto('/courses')
  await page.getByRole('button', { name: '新增课程' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('input').nth(0).fill('D001')
  await dialog.locator('input').nth(1).fill('设计基础')
  await dialog.locator('.el-select').first().click()
  await page.getByRole('option', { name: '艺术学院' }).click()
  await dialog.getByRole('button', { name: '保存课程' }).click()
  await expect.poll(() => saves).toEqual([expect.objectContaining({
    code: 'D001', name: '设计基础', collegeId: 'art', courseCategoryId: 'design', prerequisiteCourseIds: [],
  })])
})

test('enrollment management switches from course rows to student summaries', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const paths: string[] = []
  await page.route('**/api/course-selections/enrollments**', route => {
    paths.push(new URL(route.request().url()).pathname)
    return route.fulfill({ json: { items: [], total: 0 } })
  })
  await page.goto('/course-enrollments')
  await expect.poll(() => paths.length).toBe(1)
  await page.locator('.view-switch label').last().click()
  await expect.poll(() => paths).toEqual(['/api/course-selections/enrollments', '/api/course-selections/enrollments/students'])
})

import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('activation targets the active teacher and clears credentials after cancel', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/personnel/teachers?*', route => route.fulfill({ json: {
    items: [{ id: 't1', teacherNumber: 'T01', name: '教师甲', status: 'Active' }], total: 1,
  } }))
  await page.goto('/teachers')
  const open = page.getByRole('button', { name: '激活账号', exact: true })
  await open.click()
  const dialog = page.getByRole('dialog')
  await expect(dialog.locator('input').first()).toHaveValue('教师甲')
  const password = dialog.locator('input[type=password]').first()
  await password.fill('temporary')
  await dialog.locator('.el-dialog__footer button').first().click()
  await expect(dialog).toBeHidden()
  await open.click()
  await expect(password).toHaveValue('')
})

test('teacher opens the roster for the second teaching task', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  const tasks = ['设计基础', '设计实践'].map((courseName, index) => ({
    id: String(index), courseName, courseCode: 'D', taskNumber: String(index), studentCount: 0, capacity: 10,
  }))
  await page.route('**/api/course-selections/my-teaching-tasks*', route => route.fulfill({ json: tasks }))
  for (const task of tasks) {
    await page.route('**/api/course-selections/teaching-tasks/' + task.id + '/roster',
      route => route.fulfill({ json: { ...task, students: [] } }))
  }
  await page.goto('/teacher-roster')
  await page.getByText('设计实践', { exact: true }).click()
  await expect(page.locator('h3').filter({ hasText: '设计实践' })).toBeVisible()
})

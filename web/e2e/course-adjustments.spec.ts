import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

test('a teacher can select a substitute and save a draft', async ({ page }) => {
  const user = {
    id: 'teacher', userName: 'teacher', displayName: '教师',
    roles: ['Teacher'], permissions: [], effectiveDataScope: 'Self',
  }
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    switch (new URL(route.request().url()).pathname) {
      case '/api/auth/me':
        return route.fulfill({ json: user })
      case '/api/base-data/terms':
        return route.fulfill({ json: [] })
      case '/api/course-adjustments/task-options':
        return route.fulfill({ json: [{ id: 'task', taskNumber: 'CS101', courseName: '程序设计' }] })
      case '/api/course-adjustments/substitute-teacher-options':
        return route.fulfill({ json: [{ id: 'substitute', teacherNumber: 'T002', name: '李老师' }] })
      case '/api/course-adjustments/mine':
        return route.fulfill({ json: { items: [], hasMore: false } })
      case '/api/course-adjustments':
        return route.fulfill({ status: 201, json: { id: 'draft' } })
      default:
        return route.fulfill({ json: {} })
    }
  })

  await page.goto('/course-adjustments?create=1')
  const dialog = page.getByRole('dialog')
  await dialog.getByText('代课', { exact: true }).click()
  await dialog.getByRole('combobox').nth(0).click()
  await page.getByRole('option', { name: 'CS101 · 程序设计' }).click()
  await dialog.getByRole('combobox').nth(1).click()
  await page.getByRole('option', { name: '李老师 · T002' }).click()
  await dialog.getByRole('textbox').fill('参加教研活动')
  await dialog.getByText('提交后直接送审', { exact: true }).click()
  const submission = page.waitForRequest(request =>
    request.method() === 'POST' && new URL(request.url()).pathname === '/api/course-adjustments')
  await dialog.getByRole('button', { name: '保存草稿', exact: true }).click()
  expect((await submission).postDataJSON()).toEqual({
    teachingTaskId: 'task',
    type: 'Substitute',
    substituteTeacherId: 'substitute',
    reason: '参加教研活动',
    submit: false,
  })
  await expect(page.getByText('草稿已保存', { exact: true })).toBeVisible()
})

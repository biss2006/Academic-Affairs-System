import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

test('schedules a graduation retake reminder in Beijing time and reopens the saved settings', async ({ page }) => {
  const user = {
    id: 'manager', userName: 'manager', displayName: '测试教务', roles: ['AcademicAdmin'],
    permissions: [], effectiveDataScope: 'All',
  }
  const batch = {
    id: 'batch', name: '2030 届毕业资格审核', enrollmentYear: 2026, graduationYear: 2030,
    status: 'Draft', results: { items: [], total: 0 },
  }
  const reminderPath = '/api/graduation-audits/batches/batch/retake-grade-reminder'
  let saved: { academicTermId: string; sendAt: string } | undefined
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const { pathname } = new URL(route.request().url())
    switch (pathname) {
      case '/api/auth/me': return route.fulfill({ json: user })
      case '/api/plugins/runtime':
        return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
      case '/api/graduation-audits/batches': return route.fulfill({ json: [batch] })
      case '/api/graduation-audits/batches/batch': return route.fulfill({ json: batch })
      case '/api/base-data/terms': return route.fulfill({ json: [{ id: 'term', name: '2029–2030 第二学期', isCurrent: true }] })
      case reminderPath:
        if (route.request().method() === 'PUT') {
          saved = route.request().postDataJSON()
          return route.fulfill({ status: 204 })
        }
        return saved
          ? route.fulfill({ json: { ...saved, sendAt: new Date(saved.sendAt).toISOString(), processedAt: null, notificationCount: 0 } })
          : route.fulfill({ status: 204 })
      case '/api/grades/sheets': {
        const taskId = new URL(route.request().url()).searchParams.get('taskId')
        const task = { id: 'task', taskNumber: 'CS-01', courseCode: 'CS', courseName: '软件工程', teacherNames: [], classNames: [] }
        return route.fulfill({ json: { items: taskId === 'task' ? [task] : [], total: taskId === 'task' ? 1 : 0 } })
      }
      default: return route.fulfill({ json: [] })
    }
  })

  await page.goto('/graduation-audits')
  const button = page.getByRole('button', { name: '重修成绩提醒' })
  await button.click()
  const dialog = page.getByRole('dialog', { name: '重修成绩提醒' })
  await expect(dialog.getByText('2029–2030 第二学期')).toBeVisible()
  const time = dialog.getByRole('combobox', { name: /提醒时间/ })
  await time.fill('2030-05-03 09:00')
  await time.press('Tab')
  await dialog.getByRole('button', { name: '保存', exact: true }).click()
  await expect(page.getByText('重修成绩提醒已保存。')).toBeVisible()
  expect(saved).toEqual({ academicTermId: 'term', sendAt: '2030-05-03T09:00:00+08:00' })
  await button.click()
  await expect(time).toHaveValue('2030-05-03 09:00')

  await page.goto('/grades?taskId=task')
  await expect(page.getByRole('heading', { name: '软件工程', exact: true })).toBeVisible()
  await expect(page.locator('.grade-create-empty')).toBeVisible()
})

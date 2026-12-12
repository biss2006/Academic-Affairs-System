import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

test('student withdraws a pending request and can submit an optional midterm review', async ({ page }) => {
  const user = { id: 'student', userName: 'student', displayName: '学生', roles: ['Student'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let withdrawn = false
  let submitted = false
  const project = { id: 'project', batchId: 'batch', title: '校园研究', proposalStatus: 'Approved', revision: 'revision' }
  await page.route(url => url.pathname.startsWith('/api/'), route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
    if (path === '/api/graduation-theses/my-projects') return route.fulfill({ json: { items: [project], total: 1, page: 1, pageSize: 20 } })
    if (path === '/api/graduation-theses/projects/project/process/request/withdraw') {
      expect(route.request().postDataJSON()).toEqual({ revision: 'request-revision' })
      withdrawn = true
      return route.fulfill({ status: 204 })
    }
    if (path === '/api/graduation-theses/projects/project/process' && route.request().method() === 'POST') {
      expect(route.request().postDataJSON()).toMatchObject({ kind: 'Midterm', content: '自愿中期检查', revision: 'revision' })
      submitted = true
      return route.fulfill({ status: 204 })
    }
    if (path === '/api/graduation-theses/projects/project/process') return route.fulfill({ json: {
      ...project, processManagementEnabled: false, isStudent: true, canEdit: true, canChange: true, canSubmitMidterm: !submitted,
      taskReady: false, midtermReady: false, proposalDeadline: '2099-05-01', manuscriptDeadline: '2099-07-01',
      records: [{ id: 'request', kind: 'Extension', status: withdrawn ? 'Withdrawn' : 'AwaitingCollege', content: '保留原延期说明', createdAt: '2030-01-01T01:00:00Z', revision: 'request-revision', isCurrentAssignment: true, canWithdraw: !withdrawn },
        ...(submitted ? [{ id: 'midterm', kind: 'Midterm', status: 'Pending', content: '自愿中期检查', createdAt: '2030-01-02T01:00:00Z', isCurrentAssignment: true }] : [])],
    } })
    return route.fulfill({ json: [] })
  })
  await page.goto('/graduation-theses?tab=student&process=project')
  const dialog = page.getByRole('dialog', { name: '过程管理' })
  await dialog.getByRole('button', { name: '撤回事项', exact: true }).click()
  await page.getByRole('button', { name: '确定', exact: true }).click()
  await expect(dialog.getByText('已撤回', { exact: true })).toBeVisible()
  await expect(dialog.getByText('保留原延期说明', { exact: true })).toBeVisible()
  await expect(dialog.getByRole('button', { name: '撤回事项', exact: true })).toHaveCount(0)
  await dialog.getByRole('button', { name: '新增记录／申请', exact: true }).click()
  await dialog.getByLabel('事项类型').press('ArrowDown')
  await page.getByRole('option', { name: '中期检查', exact: true }).click()
  await dialog.getByLabel('内容与说明').fill('自愿中期检查')
  await dialog.getByRole('button', { name: '保存', exact: true }).click()
  await expect(dialog.getByText('自愿中期检查', { exact: true })).toBeVisible()
})

test('student acknowledges the advisor task and adds a guidance record', async ({ page }) => {
  const user = { id: 'student', userName: 'student', displayName: '学生', roles: ['Student'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let acknowledged = false
  let guidance = false
  const project = { id: 'project', batchId: 'batch', batchName: '论文', title: '校园研究', proposalStatus: 'NotSubmitted', revision: 'revision' }
  await page.route(url => url.pathname.startsWith('/api/'), route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
    if (path === '/api/graduation-theses/my-projects') return route.fulfill({ json: { items: [project], total: 1, page: 1, pageSize: 20 } })
    if (path === '/api/graduation-theses/projects/project/process/record/acknowledge') {
      expect(route.request().postDataJSON()).toMatchObject({ approved: true, revision: 'task-revision' })
      acknowledged = true
      return route.fulfill({ status: 204 })
    }
    if (path === '/api/graduation-theses/projects/project/process' && route.request().method() === 'POST') {
      expect(route.request().postDataJSON()).toMatchObject({ kind: 'Guidance', content: '讨论研究进度', revision: 'revision', requestedDeadline: null, proposedAdvisorId: null })
      guidance = true
      return route.fulfill({ status: 204 })
    }
    if (path === '/api/graduation-theses/projects/project/process') return route.fulfill({ json: {
      ...project, processManagementEnabled: true, isStudent: true, isAdvisor: false, canManage: false, canEdit: true, canChange: true, canSubmitMidterm: false,
      taskReady: acknowledged, midtermReady: false, proposalDeadline: '2099-05-01', manuscriptDeadline: '2099-07-01',
      records: [{ id: 'record', kind: 'TaskBook', status: acknowledged ? 'Approved' : 'Pending', content: '研究任务与时间安排', createdAt: '2030-01-01T01:00:00Z', revision: 'task-revision', isCurrentAssignment: true },
        ...(guidance ? [{ id: 'guidance', kind: 'Guidance', status: 'Approved', content: '讨论研究进度', createdAt: '2030-01-02T01:00:00Z', isCurrentAssignment: true }] : [])],
    } })
    return route.fulfill({ json: [] })
  })
  await page.goto('/graduation-theses?tab=student&process=project')
  const dialog = page.getByRole('dialog', { name: '过程管理' })
  await expect(dialog.getByText('研究任务与时间安排', { exact: true })).toBeVisible()
  await dialog.getByRole('button', { name: '确认任务书', exact: true }).click()
  await page.getByRole('button', { name: '确定', exact: true }).click()
  await expect(dialog.getByText('任务书已确认', { exact: true })).toBeVisible()
  await dialog.getByRole('button', { name: '新增记录／申请', exact: true }).click()
  await dialog.getByLabel('内容与说明').fill('讨论研究进度')
  await dialog.getByRole('button', { name: '保存', exact: true }).click()
  await expect(dialog.getByText('讨论研究进度', { exact: true })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog).not.toBeVisible()
  await expect(page).not.toHaveURL(/process=/)
})

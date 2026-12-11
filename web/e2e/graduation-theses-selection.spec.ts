import { expect, test } from '@playwright/test'

test('advisor submits a topic for college review', async ({ page }) => {
  const user = { id: 'teacher', userName: 'teacher', displayName: '导师', roles: ['Teacher'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let proposed = false
  await page.route(url => url.pathname.startsWith('/api/'), route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
    if (path === '/api/graduation-theses/advisees') return route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 20 } })
    if (path === '/api/graduation-theses/selection-batches') return route.fulfill({ json: [{ id: 'batch', name: '双选批次' }] })
    if (path === '/api/graduation-theses/batches/batch/selection') return route.fulfill({ json: {
      selectionDeadline: '2099-04-01', isClosed: false, canManage: false, canPropose: true, project: null,
      topics: proposed ? [{ id: 'topic', title: '校园空间研究', requirements: '空间数据与成果', capacity: 1, occupied: 0, status: 'Pending', advisorName: '导师', isMine: true }] : [], applications: [],
    } })
    if (path === '/api/graduation-theses/batches/batch/topics') {
      expect(route.request().postDataJSON()).toMatchObject({ title: '校园空间研究', requirements: '空间数据与成果', capacity: 1, revision: null })
      proposed = true
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({ json: [] })
  })
  await page.goto('/graduation-theses')
  await page.getByRole('button', { name: '选题与师生双选', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: '选题与师生双选' })
  await dialog.getByRole('button', { name: '申报课题', exact: true }).click()
  await dialog.getByLabel('论文题目').fill('校园空间研究')
  await dialog.getByLabel('研究内容、要求与成果形式').fill('空间数据与成果')
  await dialog.getByRole('button', { name: '保存', exact: true }).click()
  await expect(dialog.getByText('待学院审核', { exact: true })).toBeVisible()
  expect(proposed).toBe(true)
})

test('student applies for a published topic before the proposal batch opens', async ({ page }) => {
  const user = { id: 'student', userName: 'student', displayName: '学生', roles: ['Student'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let applied = false
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
    if (path === '/api/graduation-theses/my-projects') return route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 20 } })
    if (path === '/api/graduation-theses/selection-batches') return route.fulfill({ json: [{ id: 'batch', name: '双选批次' }] })
    if (path === '/api/graduation-theses/batches/batch/selection') return route.fulfill({ json: {
      selectionDeadline: '2099-04-01', isClosed: false, canManage: false, canPropose: false,
      project: { id: 'project', revision: 'revision', title: null },
      topics: [{ id: 'topic', title: '校园空间研究', requirements: '空间数据与成果', capacity: 1, occupied: 0, status: 'Approved', advisorName: '李老师' }],
      applications: applied ? [{ id: 'application', title: '校园空间研究', statement: '我的研究设想', status: 'Pending', studentName: '学生', studentNumber: '001', advisorName: '李老师', isMine: true }] : [],
    } })
    if (path === '/api/graduation-theses/projects/project/selection-applications') {
      expect(route.request().postDataJSON()).toMatchObject({ topicId: 'topic', statement: '我的研究设想', revision: 'revision' })
      applied = true
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({ json: [] })
  })
  await page.goto('/graduation-theses')
  await page.getByRole('button', { name: '选题与师生双选', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: '选题与师生双选' })
  await dialog.getByRole('button', { name: '申请选题', exact: true }).click()
  await dialog.getByLabel('申请说明／研究设想').fill('我的研究设想')
  await dialog.getByRole('button', { name: '申请选题', exact: true }).first().click()
  await expect(dialog.getByText('待导师确认', { exact: true })).toBeVisible()
  await expect(dialog.getByRole('button', { name: '自拟题目', exact: true })).toHaveCount(0)
  expect(applied).toBe(true)
})

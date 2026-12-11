import { expect, test } from '@playwright/test'
import type { Page } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

const api = '/api/graduation-theses'
const project = {
  id: 'project', batchId: 'batch', batchName: '2032 届论文', graduationYear: 2032, revision: 'project-revision',
  studentNumber: '001', studentName: '张同学', title: '校园空间研究', advisorId: 'advisor',
  advisorName: '李老师', proposalStatus: 'Approved', canViewArchive: true,
}
const published = { decision: 'Passed', score: 90.25, note: '完成修改' }

async function setUser(page: Page, role: string) {
  const user = {
    id: role, userName: role, displayName: role, roles: [role], permissions: [],
    collegeId: 'college', effectiveDataScope: role === 'CollegeAdmin' ? 'College' : 'Self',
  }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), route => {
    const { pathname } = new URL(route.request().url())
    if (pathname === '/api/auth/me') return route.fulfill({ json: user })
    if (pathname === '/api/plugins/runtime') return route.fulfill({
      json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }],
    })
    return route.fulfill({ json: [] })
  })
}

test('student submits a thesis PDF and can reopen the manuscript version', async ({ page }) => {
  await setUser(page, 'Student')
  await page.setViewportSize({ width: 390, height: 800 })
  let submitted = false
  await page.route(url => url.pathname.startsWith(api), route => {
    const { pathname } = new URL(route.request().url())
    switch (pathname) {
      case `${api}/my-projects`: return route.fulfill({ json: {
        items: [{ ...project, progress: submitted ? 'AdvisorReview' : 'AwaitingManuscript' }], page: 1, pageSize: 20, total: 1,
      } })
      case `${api}/projects/project/workflow`: return route.fulfill({ json: {
        ...project, progress: submitted ? 'AdvisorReview' : 'AwaitingManuscript', canSubmit: !submitted,
        rounds: [], manuscripts: submitted ? [{
          id: 'paper', version: 1, createdAt: '2032-03-05T01:00:00Z', studentNote: '候审稿',
          files: [{ id: 'pdf', fileName: '论文稿.pdf', length: 12 }],
        }] : [],
      } })
      case `${api}/manuscript-policy`: return route.fulfill({ json: { allowedExtensions: '.pdf', maxFileCount: 1, maxFileBytes: 52428800 } })
      case `${api}/projects/project/manuscripts`:
        expect(route.request().postData()).toContain('%PDF-1.7')
        expect(route.request().postData()).toContain(project.revision)
        submitted = true
        return route.fulfill({ json: { id: 'paper' } })
      default: return route.fulfill({ status: 404 })
    }
  })
  await page.goto('/graduation-theses?tab=student&workflow=project')
  const dialog = page.getByRole('dialog', { name: '论文进度' })
  await dialog.getByRole('button', { name: '提交论文 PDF' }).click()
  await dialog.getByLabel('提交说明').fill('候审稿')
  await dialog.locator('input[type=file]').setInputFiles({
    name: '论文稿.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.7 论文稿'),
  })
  await dialog.getByRole('button', { name: '提交论文 PDF' }).click()
  await expect(dialog.getByText('待导师审核', { exact: true })).toBeVisible()
  await expect(dialog.getByRole('button', { name: '论文稿.pdf' })).toBeVisible()
})

test('college reviews and publishes a selected defense result', async ({ page }) => {
  await setUser(page, 'CollegeAdmin')
  let resultPublishedAt: string | null = null
  await page.route(url => url.pathname.startsWith(api), route => {
    const { pathname } = new URL(route.request().url())
    switch (pathname) {
      case `${api}/batches`: return route.fulfill({ json: [{
        id: 'batch', name: project.batchName, collegeName: '工学院', termName: '第二学期', proposalDeadline: '2032-03-01',
        graduationYear: 2032, isOpen: true, studentCount: 1, pendingCount: 0, approvedCount: 1,
      }] })
      case `${api}/batches/batch/projects`: return route.fulfill({ json: { items: [], page: 1, pageSize: 20, total: 0 } })
      case `${api}/batches/batch/results`: return route.fulfill({ json: {
        items: [{ ...project, progress: resultPublishedAt ? 'Published' : 'ReadyToPublish', result: published, resultPublishedAt }],
        page: 1, pageSize: 50, total: 1,
      } })
      case `${api}/batches/batch/publish-results`:
        expect(route.request().postDataJSON()).toEqual({ results: [{ id: project.id, revision: project.revision }] })
        resultPublishedAt = '2032-04-12T01:00:00Z'
        return route.fulfill({ status: 204 })
      default: return route.fulfill({ status: 404 })
    }
  })
  await page.goto('/graduation-theses')
  await page.getByRole('button', { name: '复核与发布结果' }).click()
  const dialog = page.getByRole('dialog', { name: '复核与发布结果' })
  const row = dialog.getByRole('row', { name: /张同学/ })
  await expect(row.getByText('90.25')).toBeVisible()
  await row.locator('.el-checkbox').click()
  await expect(row.getByRole('checkbox')).toBeChecked()
  await dialog.getByRole('button', { name: '发布所选结果' }).click()
  await page.getByRole('dialog', { name: '发布所选结果' }).getByRole('button', { name: '确定' }).click()
  await expect(row.getByText('结果已发布', { exact: true })).toBeVisible()
  await expect(row.getByRole('checkbox')).toBeDisabled()
})

test('student uploads a final PDF after the published passing result', async ({ page }) => {
  await setUser(page, 'Student')
  await page.setViewportSize({ width: 390, height: 800 })
  let submitted = false
  await page.route(url => url.pathname.startsWith(api), route => {
    const { pathname } = new URL(route.request().url())
    switch (pathname) {
      case `${api}/my-projects`: return route.fulfill({ json: { items: [], page: 1, pageSize: 20, total: 0 } })
      case `${api}/projects/project/workflow`: return route.fulfill({ json: {
        ...project, progress: 'Published', result: published, resultPublishedAt: '2032-04-12T01:00:00Z',
        manuscripts: [], rounds: [],
      } })
      case `${api}/projects/project/archive`: return route.fulfill({ json: {
        eligible: true, canSubmit: !submitted, canReview: false, revision: project.revision,
        versions: submitted ? [{
          id: 'final', version: 1, status: 'Pending', createdAt: '2032-04-13T01:00:00Z',
          files: [{ id: 'pdf', fileName: '归档定稿.pdf', length: 14 }],
        }] : [],
      } })
      case `${api}/final-policy`: return route.fulfill({ json: {
        allowedExtensions: '.pdf', maxFileCount: 1, maxFileBytes: 52428800,
      } })
      case `${api}/projects/project/final-submissions`:
        expect(route.request().postData()).toContain('%PDF-1.7')
        expect(route.request().postData()).toContain(project.revision)
        submitted = true
        return route.fulfill({ json: { id: 'final' } })
      default: return route.fulfill({ status: 404 })
    }
  })
  await page.goto('/graduation-theses?tab=student&workflow=project')
  const dialog = page.getByRole('dialog', { name: '论文进度' })
  await dialog.getByRole('button', { name: '提交定稿 PDF' }).click()
  await dialog.locator('input[type=file]').setInputFiles({
    name: '归档定稿.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.7 final'),
  })
  await dialog.getByRole('button', { name: '提交定稿 PDF' }).click()
  await expect(dialog.getByText('待学院确认', { exact: true })).toBeVisible()
  await expect(dialog.getByRole('button', { name: '归档定稿.pdf' })).toBeVisible()
})

test('batch Excel opens the configured preview only after the user chooses it', async ({ page, context }) => {
  await setUser(page, 'CollegeAdmin')
  let previewSessions = 0
  const viewerUrl = 'https://viewer.example.test/onlinePreview?url=fixture'
  await context.route(viewerUrl, route => route.fulfill({ contentType: 'text/html', body: '<h1>Viewer fixture</h1>' }))
  await page.route(url => url.pathname.startsWith(api) || url.pathname.startsWith('/api/file-preview/'), route => {
    const { pathname } = new URL(route.request().url())
    switch (pathname) {
      case `${api}/batches`: return route.fulfill({ json: [{
        id: 'batch', name: project.batchName, collegeName: '工学院', termName: '第二学期', proposalDeadline: '2032-03-01',
        graduationYear: 2032, isOpen: true, studentCount: 1, pendingCount: 0, approvedCount: 1,
      }] })
      case `${api}/batches/batch/projects`: return route.fulfill({ json: { items: [], page: 1, pageSize: 20, total: 0 } })
      case `${api}/batches/batch/archive-export`: return route.fulfill({
        contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
        headers: { 'content-disposition': 'attachment; filename="thesis.xlsx"' },
        body: 'xlsx preview fixture',
      })
      case '/api/file-preview/availability': return route.fulfill({ json: { enabled: true, maxFileBytes: 20971520 } })
      case '/api/file-preview/sessions':
        expect(route.request().postData()).toContain('xlsx preview fixture')
        previewSessions++
        return route.fulfill({ json: { url: viewerUrl, form: null } })
      default: return route.fulfill({ status: 404 })
    }
  })

  await page.goto('/graduation-theses')
  const exportButton = page.getByRole('button', { name: '导出台账和材料清单' })
  const dialog = page.getByRole('dialog', { name: '打开文档' })
  await exportButton.click()
  const download = page.waitForEvent('download')
  await dialog.getByRole('button', { name: '直接下载' }).click()
  expect((await download).suggestedFilename()).toBe('thesis.xlsx')
  expect(previewSessions).toBe(0)
  await exportButton.click()
  const popup = page.waitForEvent('popup')
  await dialog.getByRole('button', { name: '在线预览' }).click()
  const viewer = await popup
  await expect(viewer.getByRole('heading', { name: 'Viewer fixture' })).toBeVisible()
  expect(previewSessions).toBe(1)
})

import { expect, test } from '@playwright/test'
import type { Page } from '@playwright/test'

const project = { id: 'project', batchId: 'batch', title: '校园研究', studentName: '学生', proposalStatus: 'Approved', revision: 'revision' }
async function teacher(page: Page) {
  const user = { id: 'teacher', userName: 'teacher', displayName: '导师', roles: ['Teacher'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
    if (path === '/api/graduation-theses/advisees') return route.fulfill({ json: { items: [project], page: 1, pageSize: 20, total: 1 } })
    return route.fulfill({ json: [] })
  })
}

test('advisor supplies the component score when approving the manuscript', async ({ page }) => {
  await teacher(page)
  let approved = false
  await page.route('**/api/graduation-theses/projects/project/workflow', route => route.fulfill({ json: {
    ...project, qualityManagementEnabled: true, requiresReviewScore: true, progress: approved ? 'AwaitingReviewer' : 'AdvisorReview',
    canAdvise: !approved, canViewArchive: true, rounds: [], manuscripts: [{ id: 'paper', version: 1, createdAt: '2030-01-01T01:00:00Z', files: [] }],
  } }))
  await page.route('**/api/graduation-theses/projects/project/manuscripts/paper/advisor-review', route => {
    expect(route.request().postDataJSON()).toMatchObject({ approved: true, score: 80, revision: 'revision' })
    approved = true
    return route.fulfill({ status: 204 })
  })
  await page.goto('/graduation-theses?tab=advisor&workflow=project')
  const dialog = page.getByRole('dialog', { name: '论文进度' })
  await dialog.getByLabel('评审成绩（0–100）').fill('80')
  await dialog.getByRole('button', { name: '通过论文审核', exact: true }).click()
  await expect(dialog.getByRole('button', { name: '通过论文审核', exact: true })).toHaveCount(0)
  expect(approved).toBe(true)
})

test('advisor confirms the final PDF before it reaches the college', async ({ page }) => {
  await teacher(page)
  let confirmed = false
  await page.route('**/api/graduation-theses/projects/project/workflow', route => route.fulfill({ json: {
    ...project, progress: 'Published', resultPublishedAt: '2030-06-01T01:00:00Z', canViewArchive: true,
    result: { decision: 'Passed', score: 81.1, advisorScore: 80, reviewerScore: 70, defenseScore: 90.25 }, rounds: [], manuscripts: [],
  } }))
  await page.route('**/api/graduation-theses/projects/project/archive', route => route.fulfill({ json: {
    eligible: true, revision: 'final-revision', qualityManagementEnabled: true, canAdvise: !confirmed, canReview: false,
    checklist: [{ key: 'Final', complete: true, required: true }, { key: 'AdvisorConfirmation', complete: confirmed, required: true }],
    versions: [{ id: 'final', version: 1, status: confirmed ? 'Pending' : 'AdvisorPending', createdAt: '2030-06-02T01:00:00Z', advisorApproved: confirmed ? true : null, files: [{ id: 'pdf', fileName: '定稿.pdf', length: 12 }] }],
  } }))
  await page.route('**/api/graduation-theses/projects/project/final-submissions/final/advisor-review', route => {
    expect(route.request().postDataJSON()).toMatchObject({ approved: true, revision: 'final-revision' })
    confirmed = true
    return route.fulfill({ status: 204 })
  })
  await page.goto('/graduation-theses?tab=advisor&workflow=project')
  const dialog = page.getByRole('dialog', { name: '论文进度' })
  await expect(dialog.getByText('待导师确认定稿', { exact: true })).toBeVisible()
  await dialog.getByRole('button', { name: '导师确认定稿', exact: true }).click()
  await expect(dialog.getByText('待学院确认', { exact: true })).toBeVisible()
  expect(confirmed).toBe(true)
})

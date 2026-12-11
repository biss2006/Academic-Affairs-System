import { expect, test } from '@playwright/test'
import type { Page } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

test('a college opens a thesis batch and a student sees the advisor decision', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ baseURL, locale: 'zh-CN', viewport: { width: 1280, height: 900 }, serviceWorkers: 'block' })
  const batch = {
    id: 'batch', revision: 'rev-batch', name: '2031 届论文', graduationYear: 2031,
    academicTermId: 'term', collegeId: 'college', termName: '第二学期', collegeName: '计算机学院',
    proposalDeadline: '2031-05-20', isOpen: false, studentCount: 0, pendingCount: 0, approvedCount: 0,
  }
  const project = {
    id: 'project', batchId: 'batch', batchName: batch.name, graduationYear: 2031, revision: 'rev-project',
    studentNumber: '001', studentName: '张同学', title: '', advisorId: '', advisorName: '', proposalStatus: 'NotSubmitted',
  }
  const proposal = {
    id: 'proposal', version: 1, title: '校园空间研究', note: '', status: 'Pending', createdAt: '2031-03-02T01:00:00Z',
    files: [{ id: 'file', fileName: '开题.pdf', length: 12 }],
    reviewedAt: '', reviewNote: '',
  }
  let created = false

  async function pageFor(role: string): Promise<Page> {
    const page = await context.newPage()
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
    await page.route(url => url.pathname.startsWith('/api/'), async route => {
      const path = new URL(route.request().url()).pathname
      const method = route.request().method()
      const paged = { items: batch.studentCount ? [project] : [], page: 1, pageSize: 20, total: batch.studentCount }
      switch (path) {
        case '/api/auth/me': return route.fulfill({ json: user })
        case '/api/plugins/runtime': return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
        case '/api/base-data/colleges': return route.fulfill({ json: [{ id: 'college', name: batch.collegeName, isEnabled: true }] })
        case '/api/base-data/terms': return route.fulfill({ json: [{ id: 'term', name: batch.termName, isCurrent: true }] })
        case '/api/graduation-theses/batches':
          if (method === 'POST') {
            expect(route.request().postDataJSON()).toMatchObject({
              name: batch.name, collegeId: 'college', academicTermId: 'term', proposalDeadline: batch.proposalDeadline,
            })
            created = true
            return route.fulfill({ json: { id: batch.id } })
          }
          return route.fulfill({ json: created ? [batch] : [] })
        case '/api/graduation-theses/batches/batch/open':
          batch.isOpen = true
          return route.fulfill({ status: 204 })
        case '/api/graduation-theses/batches/batch/students':
          expect(route.request().postDataJSON()).toEqual({ studentNumbers: ['001', '999'] })
          batch.studentCount = 1
          return route.fulfill({ json: [
            { studentNumber: '001', status: 'Imported' }, { studentNumber: '999', status: 'NotFound' },
          ] })
        case '/api/graduation-theses/batches/batch/advisors':
          return route.fulfill({ json: [{ id: 'advisor', name: '王老师', teacherNumber: 'T01' }] })
        case '/api/graduation-theses/projects/project/assignment':
          expect(route.request().postDataJSON()).toMatchObject({ title: proposal.title, advisorId: 'advisor', revision: 'rev-project' })
          Object.assign(project, { title: proposal.title, advisorId: 'advisor', advisorName: '王老师' })
          return route.fulfill({ status: 204 })
        case '/api/graduation-theses/batches/batch/projects':
        case '/api/graduation-theses/my-projects':
        case '/api/graduation-theses/advisees': return route.fulfill({ json: paged })
        case '/api/graduation-theses/projects/project':
          return route.fulfill({ json: {
            ...project, proposalDeadline: batch.proposalDeadline,
            canSubmit: role === 'Student' && project.proposalStatus === 'NotSubmitted',
            canReview: role === 'Teacher' && project.proposalStatus === 'Pending',
            submissions: project.proposalStatus === 'NotSubmitted' ? [] : [proposal],
          } })
        case '/api/graduation-theses/proposal-policy':
          return route.fulfill({ json: { allowedExtensions: '.pdf', maxFileBytes: 10485760, maxFileCount: 5 } })
        case '/api/graduation-theses/projects/project/proposals':
          expect(route.request().postData()).toContain('%PDF-1.7')
          project.proposalStatus = 'Pending'
          return route.fulfill({ json: { id: proposal.id } })
        case '/api/graduation-theses/projects/project/proposals/proposal/review':
          expect(route.request().postDataJSON()).toEqual({ approved: true, note: '开题方案可行', revision: project.revision })
          project.proposalStatus = proposal.status = 'Approved'
          proposal.reviewNote = '开题方案可行'
          proposal.reviewedAt = '2031-03-02T02:00:00Z'
          return route.fulfill({ status: 204 })
        default: return route.fulfill({ json: [] })
      }
    })
    return page
  }

  try {
    const manager = await pageFor('CollegeAdmin')
    await manager.goto('/graduation-theses')
    await manager.getByRole('button', { name: '新建批次' }).click()
    const create = manager.getByRole('dialog', { name: '新建批次' })
    await create.getByLabel('批次名称').fill(batch.name)
    await create.getByLabel('开题截止日期').fill(batch.proposalDeadline)
    await create.getByLabel('选题截止日期').fill('2031-04-20')
    await create.getByLabel('导师成绩权重（%）').fill('30')
    await create.getByLabel('评阅成绩权重（%）').fill('30')
    await create.getByLabel('答辩成绩权重（%）').fill('40')
    await create.getByRole('button', { name: '保存', exact: true }).click()
    await manager.getByRole('button', { name: '导入学生' }).click()
    const roster = manager.getByRole('dialog', { name: '导入学生' })
    await roster.getByRole('textbox', { name: '学号' }).fill('001\n999')
    await roster.getByRole('button', { name: '导入学生' }).click()
    await expect(roster.getByText('本学院没有该学号')).toBeVisible()
    await roster.getByRole('button', { name: '关闭', exact: true }).last().click()
    await manager.getByRole('button', { name: '分配题目和导师' }).click()
    const assignment = manager.getByRole('dialog', { name: '分配题目和导师' })
    await assignment.getByLabel('论文题目').fill(proposal.title)
    await assignment.getByRole('combobox', { name: '导师' }).click()
    await manager.getByRole('option', { name: '王老师 · T01' }).click()
    await assignment.getByRole('button', { name: '保存', exact: true }).click()
    await expect(manager.getByText(proposal.title, { exact: true })).toBeVisible()
    await manager.getByRole('button', { name: '开放开题' }).click()
    await manager.getByRole('dialog', { name: '开放开题' }).getByRole('button', { name: '确定' }).click()
    await expect(manager.getByText('已开放', { exact: true })).toBeVisible()
    await manager.close()

    const student = await pageFor('Student')
    await student.setViewportSize({ width: 390, height: 820 })
    await student.goto('/graduation-theses?tab=student&project=project')
    const submission = student.getByRole('dialog', { name: '开题材料' })
    await submission.getByRole('button', { name: '提交开题' }).click()
    await submission.locator('input[type=file]').setInputFiles({
      name: '开题.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.7 test'),
    })
    await submission.getByRole('button', { name: '提交开题' }).click()
    await expect(submission.getByText('待审核', { exact: true }).first()).toBeVisible()
    await expect(submission.getByRole('button', { name: '开题.pdf' })).toBeVisible()
    await student.close()

    const advisor = await pageFor('Teacher')
    await advisor.goto('/graduation-theses?tab=advisor&project=project')
    const review = advisor.getByRole('dialog', { name: '开题材料' })
    await review.getByLabel('审核意见').fill('开题方案可行')
    await review.getByRole('button', { name: '通过开题' }).click()
    await expect(review.getByText('已通过', { exact: true }).first()).toBeVisible()
    await advisor.close()

    const result = await pageFor('Student')
    await result.goto('/graduation-theses?tab=student&project=project')
    await expect(result.getByRole('dialog', { name: '开题材料' }).getByText('开题方案可行')).toBeVisible()
  } finally {
    await context.close()
  }
})

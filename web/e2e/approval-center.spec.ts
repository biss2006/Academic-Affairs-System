import { expect, test, type Page } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

async function mockWorkspace(page: Page, role: 'Student' | 'SuperAdmin' | 'Teacher') {
  const user = { id: 'actor', userName: 'actor', displayName: '测试账号', roles: [role], permissions: [], effectiveDataScope: role === 'SuperAdmin' ? 'All' : 'Self' }
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/approvals/pending' || path === '/api/approvals/reviewed')
      return route.fulfill({ json: { items: [], total: 0, counts: {} } })
    return route.fulfill({ json: [] })
  })
}

test('reviewed pagination isolates requests and keeps simultaneous decisions visible', async ({ page }) => {
  await mockWorkspace(page, 'SuperAdmin')
  let pendingLoads = 0
  const pages: string[] = []
  await page.route('**/api/approvals/pending?*', route => {
    pendingLoads++
    return route.fulfill({ json: { items: [], total: 0, counts: {} } })
  })
  await page.route('**/api/approvals/reviewed?*', route => {
    const params = new URL(route.request().url()).searchParams
    pages.push(params.get('page') ?? '')
    expect(params.get('pageSize')).toBe('20')
    const record = { id: 'same', type: 'GradeModification', time: '2026-11-01T00:00:00Z', title: '成绩更正', approved: true }
    const items = params.get('page') === '1'
      ? [{ ...record, comment: '学院确认' }, { ...record, comment: '学校确认' }]
      : [{ ...record, comment: '此前审核' }]
    return route.fulfill({ json: { items, total: 21 } })
  })
  await page.goto('/approvals')
  await page.locator('.approval-tabs').getByText('我的已处理').click()
  await expect(page.getByText('学院确认')).toBeVisible()
  await expect(page.getByText('学校确认')).toBeVisible()
  await page.locator('.approval-pagination .btn-next').click()
  await expect(page.getByText('此前审核')).toBeVisible()
  expect(pages).toEqual(['1', '2'])
  expect(pendingLoads).toBe(1)
})

test('failed review history does not prevent loading teacher grade options', async ({ page }) => {
  await mockWorkspace(page, 'Teacher')
  await page.route('**/api/approvals/reviewed?*', route => route.fulfill({ status: 500, json: { detail: '历史加载失败' } }))
  let gradeRequests = 0
  await page.route('**/api/approvals/grade-records', route => {
    gradeRequests++
    return route.fulfill({ json: [] })
  })
  await page.goto('/approvals')
  await expect.poll(() => gradeRequests).toBe(1)
})

test('student exemption retains the selected task and draft on a failed upload', async ({ page }) => {
  await mockWorkspace(page, 'Student')
  await page.setViewportSize({ width: 360, height: 800 })
  await page.route('**/api/approvals/my-courses', route => route.fulfill({ json: [{
    teachingTaskId: 'task-1', courseId: 'course-1', courseCode: 'M101', courseName: '高等数学',
    credits: 4, taskNumber: 'T101', academicTermName: '秋季', teacherNames: [], hasPublishedSchedule: true, schedulingMode: 'Standard',
  }] }))
  await page.route('**/api/approval-attachments/policy/*', route => route.fulfill({ json: { allowedExtensions: '.pdf', maxFileBytes: 1000000, maxFileCount: 1 } }))
  let submissions = 0
  await page.route('**/api/approvals/exemptions-with-attachments', route => {
    expect(route.request().postData()).toContain('task-1')
    expect(route.request().postData()).toContain('my draft')
    return ++submissions === 1 ? route.fulfill({ status: 409, json: { detail: '重试' } }) : route.fulfill({ status: 201, json: { id: 'new' } })
  })
  await page.goto('/approvals')
  await page.locator('.application-launcher .launch-card').first().click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.course-choice').click()
  await dialog.locator('textarea').fill('my draft')
  const submit = dialog.locator('.dialog-footer .el-button--primary')
  await submit.click()
  await expect.poll(() => submissions).toBe(1)
  await expect(submit).toBeEnabled()
  await expect(dialog.locator('textarea')).toHaveValue('my draft')
  await expect(dialog.locator('.course-choice.selected')).toContainText('高等数学')
  await submit.click()
  await expect(dialog).toBeHidden()
  expect(submissions).toBe(2)
})

test('admin saves archive departments and inspects a filtered audit record', async ({ page }) => {
  await mockWorkspace(page, 'SuperAdmin')
  await page.route('**/api/approval-archive-settings', route => route.fulfill({ json: [{ type: 'CourseExemption', departments: ['学院'] }] }))
  await page.route('**/api/approval-archive-settings/CourseExemption', route => {
    expect(route.request().method()).toBe('PUT')
    expect(route.request().postDataJSON()).toEqual({ departments: ['学院', '教务处'] })
    return route.fulfill({ status: 204 })
  })
  await page.route('**/api/approvals/audit?*', route => {
    const type = new URL(route.request().url()).searchParams.get('type')
    return route.fulfill({ json: { total: 1, items: [{ type, id: 'entry', title: type + ' record', status: 'Submitted', time: '2026-12-01T00:00:00Z' }] } })
  })
  await page.route('**/api/approvals/audit/DeferredExam/entry*', route => route.fulfill({ json: { description: '申请详情内容', events: [] } }))
  await page.goto('/approvals')
  await page.getByRole('button', { name: '存档部门' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('input').fill('学院, 教务处')
  await dialog.locator('.el-table button').click()
  await expect(dialog.locator('input')).toHaveValue('学院、教务处')
  await dialog.locator('.el-dialog__headerbtn').click()
  await expect(dialog).toBeHidden()
  await page.getByRole('button', { name: '审批审计' }).click()
  await expect(dialog).toContainText('CourseExemption record')
  await dialog.locator('.el-select__wrapper').click()
  await page.getByRole('option', { name: /缓考/ }).click()
  await expect(dialog).toContainText('DeferredExam record')
  await dialog.locator('.el-table button').click()
  await expect(page.getByText('申请详情内容', { exact: false })).toBeVisible()
})

test('pending items warn when holiday data is missing', async ({ page }) => {
  await page.clock.install({ time: new Date("2027-01-01T03:59:30Z") })
  let deadlineOnly = false
  const user = { id: 'reviewer', userName: 'reviewer', displayName: '审核员', roles: ['AcademicAdmin'], permissions: [], effectiveDataScope: 'All' }
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/approvals/course-efficiency') return route.fulfill({ json: { count: 5, onTime: 4, averageHours: 12.5 } })
    if (path === '/api/approvals/pending') deadlineOnly = new URL(route.request().url()).searchParams.get('deadlineOnly') === 'true'
    if (path === '/api/approvals/pending') return route.fulfill({ json: { items: [{ id: 'item-1', type: 'CourseExemption', title: '测试申请', desc: '申请事由', time: '2026-12-31T08:00:00Z', deadlineUtc: '2027-01-01T04:00:00Z', missingHolidayYears: [2026, 2027], college: '学院' }], total: 1, page: 1, pageSize: 20, counts: { CourseExemption: 1 }, timelinessEnabled: true } })
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/approvals/reviewed') return route.fulfill({ json: { items: [], total: 0 } })
    if (path === '/api/student-leaves/pending' || path === '/api/plugins/runtime' || path === '/api/approvals/grade-records') return route.fulfill({ json: [] })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals?tab=pending')
  const card = page.locator('.appr-card').filter({ hasText: '测试申请' })
  await expect(card.getByText('未发现 2026, 2027 年的已启用节假日同步数据，处理目标可能不准确，请联系管理员核查校历。')).toBeVisible()
  await expect(card.getByText(/一小时内到期/)).toBeVisible()
  await page.clock.fastForward(61_000)
  await expect(card.getByText(/已超时/)).toBeVisible()
  await page.getByText('只看超过处理目标的待办').click()
  await expect.poll(() => deadlineOnly).toBe(true)
  await page.getByRole('button', { name: '课程审批效率' }).click()
  await expect(page.getByText(/按时办结率 80%/)).toBeVisible()
})

test('a teacher can open a specific attendance appeal and return to all pending items', async ({ page }) => {
  const user = { id: 'teacher', userName: 'teacher', displayName: '教师', roles: ['Teacher'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const url = new URL(route.request().url())
    if (url.pathname === '/api/approvals/pending/AttendanceAppeal/student-1') {
      expect(url.searchParams.get('secondaryId')).toBe('sheet-1')
      return route.fulfill({ json: { id: 'student-1', secondaryId: 'sheet-1', type: 'AttendanceAppeal', title: '指定的申诉', desc: '理由', time: '2026-11-01T00:00:00Z', college: '学院' } })
    }
    if (url.pathname === '/api/approvals/pending') return route.fulfill({ json: { items: [], total: 0, counts: {} } })
    if (url.pathname === '/api/approvals/reviewed') return route.fulfill({ json: { items: [], total: 0 } })
    if (url.pathname === '/api/approvals/grade-records' || url.pathname === '/api/plugins/runtime') return route.fulfill({ json: [] })
    if (url.pathname === '/api/auth/me') return route.fulfill({ json: user })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals?tab=pending&type=AttendanceAppeal&id=student-1&secondaryId=sheet-1')
  await expect(page.getByText('指定的申诉')).toBeVisible()
  await page.getByRole('button', { name: '查看全部待办' }).click()
  await expect(page.getByText('指定的申诉')).toHaveCount(0)
  await expect(page).toHaveURL(/\/approvals\?tab=pending$/)
})

test('an unavailable notification target offers a way back to all pending items', async ({ page }) => {
  const user = { id: 'reviewer', userName: 'reviewer', displayName: '审核员', roles: ['CollegeAdmin'], permissions: [], effectiveDataScope: 'College' }
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path.startsWith('/api/approvals/pending/ClassroomReservation/')) return route.fulfill({ status: 404 })
    if (path === '/api/approvals/pending') return route.fulfill({ json: { items: [], total: 0, counts: {} } })
    if (path === '/api/approvals/reviewed') return route.fulfill({ json: { items: [], total: 0 } })
    if (path === '/api/student-leaves/pending' || path === '/api/plugins/runtime') return route.fulfill({ json: [] })
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals?tab=pending&type=ClassroomReservation&id=old-item')
  await expect(page.getByText('该事项已处理、不存在或当前账号无权处理。')).toBeVisible()
  await page.locator('.desktop-locale-select .el-select__wrapper').click()
  await page.getByRole('option', { name: 'English' }).click()
  await expect(page.getByText('This item is no longer pending, does not exist, or is unavailable to this account.')).toBeVisible()
  await page.getByRole('button', { name: 'Show all pending' }).click()
  await expect(page).toHaveURL(/\/approvals\?tab=pending$/)
})

test('a linked review preserves the comment after failure and refreshes the list once on retry', async ({ page }) => {
  const user = { id: 'reviewer', userName: 'reviewer', displayName: '审核员', roles: ['AcademicAdmin'], permissions: [], effectiveDataScope: 'All' }
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let attempts = 0
  let reviewedLoads = 0
  let listLoads = 0
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/approvals/reviewed') {
      reviewedLoads++
      return route.fulfill({ json: { items: [], total: 0 } })
    }
    if (path === '/api/approvals/pending/CourseExemption/item-1')
      return route.fulfill({ json: { id: 'item-1', type: 'CourseExemption', title: '免修申请', desc: '申请事由', time: '2026-11-01T00:00:00Z', college: '学院' } })
    if (path === '/api/approvals/exemptions/item-1/approve') {
      expect(route.request().postDataJSON()).toEqual({ comment: '已核对材料' })
      attempts++
      if (attempts === 1) return route.fulfill({ status: 409, json: { detail: '请重试' } })
      return route.fulfill({ status: 204 })
    }
    if (path === '/api/approvals/pending') {
      listLoads++
      return route.fulfill({ json: { items: [], total: 0, counts: {} } })
    }
    return route.fulfill({ json: [] })
  })
  await page.goto('/approvals?tab=pending&type=CourseExemption&id=item-1')
  const card = page.locator('.appr-card').filter({ hasText: '申请事由' })
  await card.getByRole('button', { name: '通过' }).click()
  const dialog = page.getByRole('dialog')
  const confirm = dialog.getByRole('button', { name: '通过', exact: true })
  await dialog.locator('textarea').fill('已核对材料')
  await confirm.click()
  await expect.poll(() => attempts).toBe(1)
  await expect(confirm).toBeEnabled()
  await expect(dialog.locator('textarea')).toHaveValue('已核对材料')
  await confirm.click()
  await expect(page).toHaveURL(/\/approvals\?tab=pending$/)
  await expect(card).toHaveCount(0)
  expect(attempts).toBe(2)
  expect(reviewedLoads).toBe(2)
  expect(listLoads).toBe(1)
})

const cases: { type: string; stage: string | null; secondaryId?: string; endpoint: string; body: Record<string, unknown> | null; reject?: boolean; progress?: boolean }[] = [
  { type: 'GradeModification', stage: 'college', endpoint: '/api/approvals/grade-modifications/item-1/college-approve', body: null },
  { type: 'GradeModification', stage: 'final', endpoint: '/api/approvals/grade-modifications/item-1/approve', body: null },
  { type: 'AttendanceAppeal', stage: null, secondaryId: 'sheet-1', endpoint: '/api/attendance/appeals/sheet-1/item-1/review', body: { approve: true, comment: null } },
  { type: 'StudentStatusChange', stage: 'final', endpoint: '/api/student-status-changes/item-1/review', body: { approved: true, comment: null }, progress: true },
  { type: 'StudentStatusChange', stage: 'receivingCollege', endpoint: '/api/student-status-changes/item-1/receiving-college-review', body: { approved: true, comment: null }, progress: true },
  { type: 'AssessmentDeclaration', stage: 'counselor', endpoint: '/api/comprehensive-assessments/declarations/item-1/review', body: { approved: true, comment: null }, progress: true },
  { type: 'TeacherCourseApplication', stage: null, endpoint: '/api/teacher-course-applications/item-1/review', body: { status: 'Approved', reviewComment: null }, progress: true },
  { type: 'ClassroomReservation', stage: null, endpoint: '/api/classroom-reservations/item-1/approve', body: { comment: null }, progress: true },
  { type: 'CampusRegistration', stage: null, endpoint: '/api/campus-registrations/applications/item-1/review', body: { approved: true, comment: null } },
  { type: 'DormitoryApplication', stage: 'counselor', endpoint: '/api/dormitory-services/applications/item-1/counselor-review', body: { approved: true, comment: null }, progress: true },
  { type: 'AttendanceAppeal', stage: null, secondaryId: 'sheet-1', endpoint: '/api/attendance/appeals/sheet-1/item-1/review', body: { approve: false, comment: '理由不充分' }, reject: true },
  { type: 'TeacherCourseApplication', stage: null, endpoint: '/api/teacher-course-applications/item-1/review', body: { status: 'Rejected', reviewComment: '理由不充分' }, reject: true },
  { type: 'CourseExemption', stage: null, endpoint: '/api/approvals/exemptions/item-1/approve', body: { comment: '' }, progress: true },
  { type: 'CourseAdjustment', stage: null, endpoint: '/api/course-adjustments/item-1/approve', body: null, progress: true },
]

for (const scenario of cases) test(`${scenario.type} ${scenario.stage ?? 'review'} can be ${scenario.reject ? 'rejected' : 'approved'} from the approval center`, async ({ page }) => {
  if (scenario.type === 'StudentStatusChange') await page.setViewportSize({ width: 360, height: 800 })
  const pageErrors: string[] = []
  page.on('pageerror', error => pageErrors.push(error.message))
  const roles = scenario.type === 'AssessmentDeclaration' ? ['Counselor'] : scenario.stage === 'receivingCollege' ? ['CollegeAdmin'] : ['AcademicAdmin']
  const user = { id: 'reviewer', userName: 'reviewer', displayName: '审核员', roles, permissions: [], effectiveDataScope: 'All' }
  await page.addInitScript((savedUser) => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let reviewed = false
  let overdueRequested = false
  let reviewedRequests = 0
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const url = new URL(route.request().url())
    if (url.pathname === '/api/approvals/reviewed') {
      reviewedRequests++
      return route.fulfill({ json: { items: [], total: 0 } })
    }
    if (url.pathname === '/api/student-leaves/pending') return route.fulfill({ json: [] })
    if (url.pathname === '/api/approvals/pending') {
      if (url.searchParams.has('overdueHours')) {
        expect(url.searchParams.get('overdueHours')).toBe('72')
        overdueRequested = true
      }
      const items = reviewed ? [] : [{ id: 'item-1', secondaryId: scenario.secondaryId, type: scenario.type, stage: scenario.stage, label: '申请', title: '学生 — 《课程》', desc: '申请事由', time: '2026-11-01T00:00:00Z', college: '学院' }]
      return route.fulfill({ json: { items, total: items.length, page: 1, pageSize: 20, counts: reviewed ? {} : { [scenario.type]: 1 } } })
    }
    if (url.pathname === scenario.endpoint) {
      expect(route.request().method()).toBe('POST')
      expect(route.request().postDataJSON()).toEqual(scenario.body)
      reviewed = true
      return route.fulfill({ status: 204 })
    }
    if (url.pathname === `/api/approvals/progress/${scenario.type}/item-1`)
      return route.fulfill({ json: { type: scenario.type, id: 'item-1', historyIncomplete: scenario.type === 'StudentStatusChange', steps: [{ kind: scenario.type === 'TeacherCourseApplication' ? 'started' : 'submitted', time: '2026-11-01T00:00:00Z', comment: null }] } })
    if (url.pathname === '/api/auth/me') return route.fulfill({ json: user })
    if (url.pathname === '/api/plugins/runtime') return route.fulfill({ json: [] })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals')
  const card = page.locator('.appr-card').filter({ hasText: '申请事由' })
  await expect(card).toBeVisible()
  if (scenario.type === 'StudentStatusChange') {
    const cardBox = await card.boundingBox()
    expect(cardBox).not.toBeNull()
    for (const button of await card.locator('.appr-actions button').all()) {
      const box = await button.boundingBox()
      expect(box).not.toBeNull()
      expect(box!.x + box!.width).toBeLessThanOrEqual(cardBox!.x + cardBox!.width + 1)
    }
  }
  if (scenario.type === 'AttendanceAppeal' && !scenario.reject) {
    await page.locator('.approval-overdue-filter .el-switch').click()
    await expect.poll(() => overdueRequested).toBe(true)
    expect(reviewedRequests).toBe(1)
    await expect(page.getByText('按每条事项显示的时间计算，阈值保存在当前浏览器。')).toBeVisible()
  }
  if (scenario.progress) {
    await card.getByRole('button', { name: '办理进度' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByText(scenario.type === 'TeacherCourseApplication' ? '本次申报开始' : '已提交')).toBeVisible()
    if (scenario.type === 'StudentStatusChange') await expect(dialog.getByText('该申请部分办理详情未留存。')).toBeVisible()
    await dialog.locator('.el-dialog__headerbtn').click()
    await expect(dialog).toBeHidden()
  }
  if (scenario.reject) {
    await card.getByRole('button', { name: '驳回' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.locator('textarea').fill('理由不充分')
    await dialog.getByRole('button', { name: '确认驳回' }).click()
  } else {
    await card.getByRole('button', { name: '通过' }).click()
    if (scenario.type === 'CourseExemption') await page.getByRole('dialog').getByRole('button', { name: '通过', exact: true }).click()
  }
  await expect(card).toHaveCount(0)
  expect(reviewed).toBe(true)
  expect(pageErrors).toEqual([])
})

test('student reminder refreshes progress and prevents another submission', async ({ page }) => {
  const user = { id: 'student', userName: 'student', displayName: '学生', roles: ['Student'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript((savedUser) => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  let sends = 0
  await page.setViewportSize({ width: 390, height: 844 })
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/approvals/progress/CourseExemption/item-1/remind' && route.request().method() === 'POST') {
      sends++
      return route.fulfill({ status: 204 })
    }
    if (path === '/api/approvals/progress/CourseExemption/item-1')
      return route.fulfill({ json: { steps: [], reminder: {
        deadlineUtc: '2026-01-01T00:00:00Z', missingHolidayYears: [], canSend: !sends,
        lastSentUtc: sends ? '2026-02-01T00:00:00Z' : null, nextAllowedUtc: '2026-02-02T00:00:00Z',
      } } })
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime' || path.startsWith('/api/approvals/')) return route.fulfill({ json: [] })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals?progressType=CourseExemption&progressId=item-1')
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: '发送站内催办' }).click()
  await expect(dialog.getByText(/最近催办/)).toBeVisible()
  await expect(dialog.getByRole('button', { name: '发送站内催办' })).toHaveCount(0)
  expect(sends).toBe(1)
})

test('a student can open status change progress from a link', async ({ page }) => {
  const user = { id: 'student', userName: 'student', displayName: '学生', roles: ['Student'], permissions: [], effectiveDataScope: 'Self' }
  await page.addInitScript((savedUser) => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/approvals/progress/StudentStatusChange/item-1')
      return route.fulfill({ json: { type: 'StudentStatusChange', id: 'item-1', historyIncomplete: false, steps: [{ kind: 'submitted', time: '2026-11-01T00:00:00Z' }, { kind: 'counselorApproved', time: '2026-11-02T00:00:00Z', comment: '同意' }] } })
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime' || path.startsWith('/api/approvals/')) return route.fulfill({ json: [] })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals?progressType=StudentStatusChange&progressId=item-1')
  const dialog = page.getByRole('dialog')
  await expect(dialog.getByText('辅导员审核通过')).toBeVisible()
  await expect(dialog.getByText('同意')).toBeVisible()
})

for (const scenario of [
  { type: 'GradeSheet', kind: 'returned', label: '已退回修改', cycle: true },
  { type: 'GradeSubmissionBatch', kind: 'approved', label: '审核通过', cycle: true },
  { type: 'ExperimentGradeSheet', kind: 'published', label: '已发布', cycle: true },
  { type: 'AssessmentDeclaration', kind: 'counselorApproved', label: '辅导员审核通过', cycle: true },
  { type: 'AssessmentAppeal', kind: 'rejected', label: '审核驳回', cycle: false },
]) test(`${scenario.type} shows its recorded progress`, async ({ page }) => {
  const user = { id: 'reviewer', userName: 'reviewer', displayName: '审核员', roles: ['AcademicAdmin'], permissions: [], effectiveDataScope: 'All' }
  await page.addInitScript((savedUser) => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/approvals/pending') {
      const item = { id: 'item-1', type: scenario.type, label: '申请', title: '课程', desc: '测试进度', time: '2026-11-01T00:00:00Z', college: '学院' }
      return route.fulfill({ json: { items: [item], total: 1, page: 1, pageSize: 20, counts: { [scenario.type]: 1 } } })
    }
    if (path === `/api/approvals/progress/${scenario.type}/item-1`)
      return route.fulfill({ json: { type: scenario.type, id: 'item-1', historyIncomplete: false, steps: [{ kind: 'submitted', time: '2026-11-01T00:00:00Z' }, { kind: scenario.kind, time: '2026-11-02T00:00:00Z', comment: '审核意见' }] } })
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime') return route.fulfill({ json: [] })
    return route.fulfill({ json: {} })
  })
  await page.goto('/approvals')
  await page.locator('.appr-card').filter({ hasText: '测试进度' }).getByRole('button', { name: '办理进度' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog.getByText(scenario.label)).toBeVisible()
  await expect(dialog.getByText('审核意见')).toBeVisible()
  await expect(dialog.getByRole('button', { name: '下载 Word 申请表' })).toHaveCount(scenario.type === 'AssessmentAppeal' ? 0 : 1)
  if (scenario.cycle) await expect(dialog.getByText('这里只展示当前提交轮次。')).toBeVisible()
})

import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

test.beforeEach(async ({ page }) => {
  await moduleSession(page, 'Teacher', 'mingxu.experiments')
  const project = {
    id: 'project', code: 'P1', courseCode: 'CS', courseName: '课程', taskNumber: 'CS-01',
    name: '实验一', arrangementMode: 'SelfScheduled', status: 'Draft', teachingTaskStatus: 'Published',
    academicTermId: 'term', classNames: ['一班'], teacherNames: ['教师'], startDate: '2030-01-01',
    sessions: [{ id: 'slot', canManage: true, sessionDate: '2030-01-02', startPeriod: 1, periodCount: 2, status: 'Open' }],
  }
  await page.route('**/api/experiments/options*', route => route.fulfill({ json: {
    tasks: [], colleges: [], scheduleEntries: [], teachers: [], classrooms: [],
    periods: [{ academicTermId: 'term', periodNumber: 1, name: '第一节' }],
  } }))
  await page.route('**/api/experiments/management*', route =>
    route.fulfill({ json: { items: [project], total: 1 } }))
})

test('teacher can edit batch names and add a second time slot', async ({ page }) => {
  const writes: unknown[] = []
  await page.route('**/api/experiments/batch/names', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/experiments')
  await page.locator('.project-table .el-checkbox').first().click()
  await page.getByRole('button', { name: '批量改名' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('textarea').fill('新项目名')
  await switchLanguage(page, true)
  await expect(dialog.locator('textarea')).toHaveValue('新项目名')
  await switchLanguage(page, false)
  await dialog.getByRole('button', { name: '保存名称' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ projectIds: ['project'], names: ['新项目名'] }])
  await page.getByRole('button', { name: '批量开放场次' }).click()
  await dialog.locator('.el-select').first().click()
  await page.getByRole('option', { name: /实验一/ }).click()
  await dialog.getByText('批量安排实验场次', { exact: true }).click()
  await dialog.getByRole('button', { name: '追加时段' }).click()
  await expect(dialog.locator('.batch-session-row')).toHaveCount(2)
})

test('proxy booking posts the selected student and reloads participants', async ({ page }) => {
  const student = { studentId: 'student', studentNumber: '001', name: '测试学生', className: '一班' }
  const bookings: unknown[] = []
  await page.route('**/api/experiments/sessions/slot/participants', route =>
    route.fulfill({ json: bookings.length ? [student] : [] }))
  await page.route('**/api/experiments/sessions/slot/eligible-students*', route =>
    route.fulfill({ json: { items: [student], total: 1 } }))
  await page.route('**/api/experiments/sessions/slot/proxy-bookings/batch', route => {
    bookings.push(route.request().postDataJSON())
    return route.fulfill({ json: { bookedCount: 1 } })
  })
  await page.goto('/experiments')
  await page.getByRole('button', { name: '查看场次与名单' }).click()
  await page.getByRole('button', { name: '预约名单' }).click()
  await page.getByRole('button', { name: '教师代选' }).click()
  await page.getByRole('dialog').filter({ hasText: '测试学生' }).locator('tbody .el-checkbox').first().click()
  await page.getByRole('button', { name: /确认代选/ }).click()
  await expect(page.getByRole('dialog')).toHaveCount(1)
  await expect(page.getByRole('dialog')).toContainText('测试学生')
  expect(bookings).toEqual([{ studentIds: ['student'] }])
})

test('published project correction sends only editable content', async ({ page }) => {
  const project = { id: 'live', status: 'Published', teachingTaskStatus: 'Published',
    code: 'L1', name: '实验二', arrangementMode: 'SelfScheduled', classNames: [], teacherNames: [],
    startDate: '2030-01-01', endDate: '2030-05-01', selectionStartsAt: '2029-12-01T08:00:00',
    selectionEndsAt: '2029-12-31T08:00:00', sessions: [] }
  const writes: unknown[] = []
  await page.route('**/api/experiments/management*', route =>
    route.fulfill({ json: { items: [project], total: 1 } }))
  await page.route('**/api/experiments/live/published-details', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/experiments')
  await page.getByRole('button', { name: '修正内容' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog.locator('.el-date-editor input').last()).toBeDisabled()
  await dialog.getByPlaceholder('如 数据库事务与并发实验').fill('实验二修订')
  await dialog.getByRole('button', { name: '保存修正' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ name: '实验二修订', description: null, requirements: null }])
})

test('teacher schedules one session with the selected room and instructor', async ({ page }) => {
  await page.route('**/api/experiments/options*', route => route.fulfill({ json: {
    tasks: [], colleges: [], scheduleEntries: [],
    classrooms: [{ id: 'lab', campusName: '东区', buildingName: '实验楼', name: 'A101', capacity: 40 }],
    teachers: [{ teachingTaskId: 'project', teacherId: 'teacher', teacherNumber: 'T1', teacherName: '任课教师' }],
    periods: [{ academicTermId: 'term', periodNumber: 1, name: '第一节', startsAt: '08:00', endsAt: '08:45' }],
  } }))
  const writes: unknown[] = []
  await page.route('**/api/experiments/project/sessions', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/experiments')
  await page.getByRole('button', { name: '安排场次', exact: true }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').nth(1).click()
  await page.getByRole('option', { name: /A101/ }).click()
  await dialog.locator('.el-select').nth(2).click()
  await page.getByRole('option', { name: /任课教师/ }).click()
  await dialog.getByRole('heading').click()
  await dialog.getByRole('button', { name: '保存场次' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([expect.objectContaining({ classroomId: 'lab', sessionDate: '2030-01-01',
    startPeriod: 1, instructorTeacherIds: ['teacher'] })])
})

test('student books on desktop and cancels on mobile without duplicate cards', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.experiments')
  const actions: string[] = []
  const slot = { id: 'slot', sessionDate: '2030-01-02', startPeriod: 1, periodCount: 2,
    campusName: '东区', buildingName: '实验楼', classroomName: 'A101', capacity: 3, reservedCount: 1, remainingCount: 2 }
  await page.route('**/api/experiments/student*', route => route.fulfill({ json: [{
    id: 'project', code: 'P1', name: '实验一', courseCode: 'CS', courseName: '课程', taskNumber: 'CS-01',
    teacherNames: [], classNames: [], status: 'Published', teachingTaskStatus: 'Published',
    arrangementMode: 'SelfScheduled', sessions: [slot, { ...slot, id: 'full', reservedCount: 3, remainingCount: 0 }],
    myBooking: actions.length === 1 ? { id: 'booking', experimentSessionId: 'slot' } : null,
  }] }))
  for (const path of ['sessions/slot/book', 'bookings/booking']) {
    await page.route('**/api/experiments/' + path, route => {
      actions.push(route.request().method() + ' ' + path)
      return route.fulfill({ status: 204 })
    })
  }
  await page.goto('/experiments')
  await page.getByRole('button', { name: '选择场次' }).click()
  await expect(page.locator('.mobile-project-cards')).toBeHidden()
  const options = page.locator('.student-session-option button')
  await expect(options.last()).toBeDisabled()
  await options.first().click()
  await page.getByRole('button', { name: '确认预约' }).click()
  await expect(page.getByRole('button', { name: '查看场次', exact: true })).toBeVisible()
  await page.setViewportSize({ width: 390, height: 844 })
  await expect(page.locator('.student-project-table')).toBeHidden()
  await page.locator('.mobile-cancel-booking').click()
  await page.getByRole('dialog').getByRole('button', { name: '取消预约' }).click()
  await expect(page.locator('.mobile-session-list button').first()).toBeEnabled()
  expect(actions).toEqual(['POST sessions/slot/book', 'DELETE bookings/booking'])
})

test('changing the course cancels stale options and management queries', async ({ page }) => {
  const delayed = Promise.withResolvers<void>()
  const old = (url: URL) => url.searchParams.get('courseKeyword') === 'old'
  for (const endpoint of ['options', 'management']) {
    await page.route('**/api/experiments/' + endpoint + '*', async route => {
      const url = new URL(route.request().url())
      if (old(url)) await delayed.promise
      if (endpoint === 'options') return route.fallback()
      const name = url.searchParams.get('courseKeyword') ?? '初始课程'
      await route.fulfill({ json: { total: 1, items: [{ id: name, name, status: 'Draft', code: 'P',
        courseCode: 'CS', courseName: name, taskNumber: 'A', arrangementMode: 'SelfScheduled',
        sessions: [], classNames: [], teacherNames: [] }] } })
    })
  }
  await page.goto('/experiments')
  const list = page.locator('.project-list')
  await expect(list).toContainText('初始课程')
  const input = page.getByPlaceholder('课程名称或编码', { exact: true })
  const paths = ['options', 'management']
  const started = paths.map(path => page.waitForRequest(req => req.url().includes('/experiments/' + path) && old(new URL(req.url()))))
  await input.fill('old')
  await input.press('Enter')
  await Promise.all(started)
  const cancelled = paths.map(path => page.waitForEvent('requestfailed', req => req.url().includes('/experiments/' + path) && old(new URL(req.url()))))
  await input.fill(' 新课程 ')
  await input.press('Enter')
  await Promise.all(cancelled)
  delayed.resolve()
  await expect(list).toContainText('新课程')
  await expect(list).not.toContainText('old')
})

test('self-scheduled projects restrict task selection to the same course and term', async ({ page }) => {
  const tasks = ['A', 'A', 'B', 'A'].map((courseId, index) => ({
    id: String(index), courseId, courseCode: courseId, courseName: courseId, taskNumber: `CS-0${index}`,
    academicTermId: index === 3 ? 'other' : 'term', termName: 'Spring', classNames: [],
    termStartDate: '2030-01-01', termEndDate: '2030-06-01',
  }))
  await page.route('**/api/experiments/options*', route => route.fulfill({ json: {
    tasks, colleges: [], scheduleEntries: [], periods: [], teachers: [], classrooms: [],
  } }))
  await page.goto('/experiments')
  await page.getByRole('button', { name: '批量设置实验任务' }).first().click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.mode-choice label').last().click()
  await dialog.getByText('逐行粘贴名称').click()
  const names = dialog.locator('textarea').first()
  await names.fill('Lab A\n\nLab B')
  await expect(dialog.getByText(/已输入 2 行有效名称/)).toBeVisible()
  await switchLanguage(page, true)
  await expect(names).toHaveValue('Lab A\n\nLab B')
  await switchLanguage(page, false)
  const choices = dialog.locator('.task-picker-course .el-checkbox')
  await choices.first().click()
  await expect(choices.nth(1).locator('input')).toBeEnabled()
  await expect(choices.nth(2).locator('input')).toBeDisabled()
  await expect(choices.nth(3).locator('input')).toBeDisabled()
  await dialog.locator('.mode-choice label').first().click()
  await expect(choices.nth(2).locator('input')).toBeEnabled()
})

test('teacher checks rubric weights before creating an experiment grade sheet', async ({ page }) => {
  const writes: unknown[] = []
  await page.route('**/api/experiment-grades/management*', route => route.fulfill({ json: {
    total: 1, page: 1, pageSize: 20, items: [{ teachingTaskId: 'task', teacherNames: [],
      projects: [{ id: 'project', name: 'Lab', taskStatus: 'Published' }] }],
  } }))
  await page.route('**/api/experiment-grades/sheets', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/experiment-grades')
  await page.getByRole('button', { name: '建立成绩单' }).first().click()
  const dialog = page.getByRole('dialog')
  const rows = dialog.locator('.rubric-row')
  await expect(rows).toHaveCount(4)
  await dialog.getByRole('button', { name: '增加评分项' }).click()
  await dialog.getByRole('button', { name: '建立成绩单' }).click()
  await expect(dialog).toBeVisible()
  await rows.last().getByRole('button').click()
  await dialog.getByRole('button', { name: '建立成绩单' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([expect.objectContaining({ experimentProjectId: 'project', passScore: 60,
    items: [35, 20, 35, 10].map(weight => expect.objectContaining({ weight })) })])
})

for (const edit of [true, false]) {
  test(edit ? 'lab submission waits for a successful save and preserves failed edits'
    : 'lab review supports return, approval and confirmed publication', async ({ page }) => {
    if (!edit) await moduleSession(page, 'CollegeAdmin', 'mingxu.experiments')
    let status = edit ? 'Draft' : 'Submitted'
    let failSave = true
    const actions: string[] = []
    const payloads: unknown[] = []
    const sheet = { id: 'sheet', projectName: 'Lab', passScore: 60, recordTotal: 1,
      items: [{ id: 'item', name: 'Test', weight: 100 }],
      records: [{ id: 'record', name: 'Test', participationStatus: 'Completed', attemptNumber: 1,
        itemScores: [{ experimentGradeItemId: 'item', score: 70 }] }],
    }
    await page.route('**/api/experiment-grades/management*', route => route.fulfill({ json: {
      total: 1, page: 1, pageSize: 20, items: [{ teachingTaskId: 'task', teacherNames: [],
        projects: [{ id: 'project', name: 'Lab', sheet: { id: 'sheet', status } }] }],
    } }))
    await page.route('**/api/experiment-grades/sheets/sheet**', route => {
      const request = route.request()
      if (request.method() === 'GET') return route.fulfill({ json: {
        sheet: { ...sheet, status }, canEdit: edit && status === 'Draft',
        canReview: !edit && status === 'Submitted', canPublish: status === 'Approved',
      } })
      const action = new URL(request.url()).pathname.split('/').pop() ?? ''
      actions.push(action)
      if (request.postData()) payloads.push(request.postDataJSON())
      if (action === 'records' && failSave) {
        failSave = false
        return route.fulfill({ status: 422, json: { title: 'Check score' } })
      }
      if (action === 'submit') status = 'Submitted'
      if (action === 'approve') status = 'Approved'
      if (action === 'publish') status = 'Published'
      return route.fulfill({ status: 204 })
    })
    await page.goto('/experiment-grades')
    await page.getByRole('button', { name: '打开成绩单' }).first().click()
    const work = page.locator('.grade-workbench')
    const button = (name: string) => work.getByRole('button', { name, exact: true })
    const confirm = (name: string) => page.locator('.el-message-box').getByRole('button', { name }).click()
    const score = work.locator('[data-score-grid] input')
    await expect(work.locator('.record-total')).toHaveText('70')
    await expect(work.locator('.workbench-metrics b')).toHaveText(['1', '70.0', '1', '1'])
    if (edit) {
      await score.fill('86')
      await score.blur()
      await expect(work.locator('.record-total')).toHaveText('86')
      await button('提交审核').click()
      await confirm('确认提交')
      await expect.poll(() => actions).toEqual(['records'])
      await expect(score).toHaveValue('86')
      await button('提交审核').click()
      await confirm('确认提交')
      await expect(button('提交审核')).toHaveCount(0)
      expect(actions).toEqual(['records', 'records', 'submit'])
      expect(payloads[0]).toEqual(payloads[1])
      expect(payloads[0]).toMatchObject({ records: [{ id: 'record', itemScores: [{ score: 86 }] }] })
    } else {
      await expect(score).toHaveCount(0)
      await button('退回修改').click()
      await page.locator('.el-message-box textarea').fill('Check evidence')
      await confirm('确认退回')
      await expect.poll(() => actions).toEqual(['return'])
      expect(payloads[0]).toEqual({ comment: 'Check evidence' })
      // The mock returns a resubmitted sheet for the next decision.
      await button('审核通过').click()
      await button('发布成绩').click()
      await confirm('确认发布')
      await expect(button('发布成绩')).toHaveCount(0)
      expect(actions).toEqual(['return', 'approve', 'publish'])
    }
  })
}

test('lab grades debounce edits, skip reverted scores and reload an imported sheet', async ({ page }) => {
  await page.clock.install()
  const writes: number[] = []
  let imported = false
  await page.route('**/api/experiment-grades/management*', route => route.fulfill({ json: {
    total: 1, page: 1, pageSize: 20, items: [{ teachingTaskId: 'task', teacherNames: [],
      projects: [{ id: 'project', name: 'Lab', sheet: { id: 'sheet', status: 'Draft' } }] }],
  } }))
  await page.route('**/api/experiment-grades/sheets/sheet**', route => {
    const request = route.request()
    if (request.method() === 'PUT') {
      writes.push(request.postDataJSON().records[0].itemScores[0].score)
      return route.fulfill({ status: 204 })
    }
    if (request.url().endsWith('/import')) {
      imported = request.headers()['content-type'].includes('multipart/form-data')
      return route.fulfill({ json: { updated: 1 } })
    }
    return route.fulfill({ json: { canEdit: true, sheet: {
      id: 'sheet', projectName: 'Lab', passScore: 60, recordTotal: 1, status: 'Draft',
      items: [{ id: 'item', name: 'Test', weight: 100 }],
      records: [{ id: 'record', name: 'Test', participationStatus: 'Completed', attemptNumber: 1,
        itemScores: [{ experimentGradeItemId: 'item', score: imported ? 94 : 70 }] }],
    } } })
  })
  await page.goto('/experiment-grades')
  await page.getByRole('button', { name: '打开成绩单' }).first().click()
  const work = page.locator('.grade-workbench')
  const score = work.locator('[data-score-grid] input')
  const change = async (value: string) => {
    await score.fill(value)
    await score.blur()
    await expect(work.locator('.record-total')).toHaveText(value)
  }
  await change('79')
  await change('70')
  await page.clock.fastForward(61_000)
  await change('81')
  await page.clock.fastForward(30_000)
  await change('82')
  await page.clock.fastForward(35_000)
  expect(writes).toEqual([])
  await page.clock.fastForward(26_000)
  await expect(work.locator('.autosave-state')).toHaveText('已自动保存')
  expect(writes).toEqual([82])
  const chooser = page.waitForEvent('filechooser')
  await work.getByRole('button', { name: 'Excel 导入' }).click()
  await (await chooser).setFiles({ name: 'scores.xlsx', mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from('mock') })
  await expect(score).toHaveValue('94')
  await page.clock.fastForward(61_000)
  expect(writes).toEqual([82])
})

test('opening a second lab sheet cancels the first detail request', async ({ page }) => {
  await page.route('**/api/experiment-grades/management*', route => route.fulfill({ json: {
    total: 1, page: 1, pageSize: 20, items: [{ teachingTaskId: 'task', teacherNames: [],
      projects: ['first', 'second'].map(id => ({ id, name: id, sheet: { id, status: 'Draft' } })) }],
  } }))
  const { promise: pending, resolve: release } = Promise.withResolvers<void>()
  await page.route('**/experiment-grades/sheets/first?*', async route => {
    await pending
    await route.fulfill({ json: { sheet: { id: 'first', projectName: 'Old', items: [], records: [] } } })
  })
  await page.route('**/experiment-grades/sheets/second?*', route => route.fulfill({ json: {
    sheet: { id: 'second', projectName: 'New', items: [], records: [], status: 'Draft' },
  } }))
  await page.goto('/experiment-grades')
  const open = page.getByRole('button', { name: '打开成绩单' })
  const first = page.waitForRequest('**/sheets/first?*')
  await open.first().click()
  await first
  const cancelled = page.waitForEvent('requestfailed', request => request.url().includes('/sheets/first?'))
  try {
    await page.locator('.experiment-grade-drawer .el-drawer__close-btn').click()
    await open.last().click()
    await cancelled
    await expect(page.locator('.workbench-head h3')).toHaveText('New')
  } finally {
    release()
  }
})

import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

test('manager opens the offering roster and filters both lists', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/course-selections/'
  await page.route(root + 'configuration-options', route => route.fulfill({ json: { grades: [] } }))
  await page.route(root + 'rounds', route => route.fulfill({ json: [{ id: 'spring', name: '春季', status: 'Open' }] }))
  const offering = { id: 'lab', taskName: '实验课', teacherNames: [], classNames: [], capacity: 30, enrolledCount: 1 }
  await page.route(root + 'rounds/spring/offerings', route => route.fulfill({ json: [offering] }))
  const queries: URLSearchParams[] = []
  await page.route(root + 'offerings/lab/roster*', route => {
    queries.push(new URL(route.request().url()).searchParams)
    return route.fulfill({ json: { ...offering, students: [{ name: '李同学' }], waitlist: [{ name: '周同学' }] } })
  })
  await page.goto('/course-selections')
  await page.getByRole('button', { name: '名单管理' }).click()
  const drawer = page.locator('.el-drawer')
  await expect(drawer).toContainText('李同学')
  await expect(drawer).toContainText('周同学')
  await drawer.locator('.roster-filter .el-input input').first().fill(' 李 ')
  await drawer.locator('.roster-filter button').last().click()
  await expect.poll(() => queries.at(-1)?.get('keyword')).toBe('李')
  expect(queries.at(-1)?.get('studentPage')).toBe('1')
  expect(queries.at(-1)?.get('waitlistPage')).toBe('1')
})

test('manager reviews ranked demand and filters the queue on a narrow screen', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await moduleSession(page, 'SuperAdmin')
  const root = '**/api/course-selections/'
  await page.route(root + 'configuration-options', route => route.fulfill({ json: { grades: [] } }))
  await page.route(root + 'rounds', route => route.fulfill({ json: [{ id: 'spring', name: '春季', status: 'Open' }] }))
  await page.route(root + 'rounds/spring/offerings', route => route.fulfill({ json: [] }))
  await page.route(root + 'rounds/spring/demand?*', route => {
    const filtered = new URL(route.request().url()).searchParams.get('waitingOnly') === 'true'
    const row = { courseCode: 'CS', courseName: '程序设计', taskNumber: 'A', enrolled: 8, waiting: 2,
      capacity: 8, taskCapacity: 12, roomCapacity: 9, extraSeats: 1, advice: '可部分扩容' }
    return route.fulfill({ json: {
      total: filtered ? 1 : 2, enrolled: filtered ? 8 : 10, waiting: 2,
      items: filtered ? [row] : [row, { ...row, taskNumber: 'B', waiting: 0, enrolled: 2, extraSeats: 0 }],
    } })
  })
  await page.goto('/course-selections')
  await page.getByRole('button', { name: '选课需求分析' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toContainText('满足率 83.3%')
  await dialog.getByText('仅看有候补的教学班').click()
  await expect(dialog).toContainText('满足率 80%')
  await expect(dialog).toContainText('125%')
  await expect(dialog).toContainText('建议增额 1 人')
  expect(await dialog.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBeTruthy()
})

test('advisor retains a substitute preview across languages and checks other rounds by teaching week', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.graduation')
  const root = '**/api/course-selections/'
  await page.route(root + 'rounds', route => route.fulfill({ json: [{
    id: 'round', academicTermId: 'term', name: '春季', status: 'Open', maxCredits: 10, isAvailableNow: true,
  }] }))
  await page.route('**/api/student/academic-planning', route => route.fulfill({ json: {
    plan: { id: 'plan', nextSemester: 4 }, baseline: { creditGap: 6 },
    termMap: [{ semester: 3, academicTermId: 'term' }],
    courses: [{ courseId: 'lab', courseName: '实验课', type: 'Required', recommendedSemester: 2,
      status: 'Failed', substituteCourseIds: ['alt'], prerequisites: [] }],
  } }))
  const schedule = { dayOfWeek: 2, startPeriod: 1, periodCount: 2, startWeek: 1, endWeek: 16, weekPattern: 'Odd' }
  await page.route(root + 'student/enrollments?*', route => route.fulfill({ json: [] }))
  await page.route(root + 'student/options?*', route => route.fulfill({ json: {
    otherRoundClasses: ['X', 'Y', 'Z'].map(id => ({
      courseId: id, taskNumber: id, courseName: '其他批次' + id,
      schedules: [{ ...schedule, periodCount: id === 'Z' ? 2 : 1, weekPattern: id === 'Z' ? 'Even' : 'Odd' }],
    })),
    offerings: ['lab', 'alt'].map(id => ({ id, courseId: id, courseCode: id, courseName: id === 'lab' ? '实验课' : '替代班',
      taskNumber: id, credits: 2, teacherNames: [], schedules: [schedule], enrolledCount: 2,
      capacity: 12, enrollmentStatus: 'None', isRetake: id === 'lab' })),
  } }))
  await page.goto('/course-selections')
  const panel = page.locator('.plan-trial')
  await panel.getByText('培养方案选课助手').click()
  await expect(panel).toContainText('已过建议学期')
  await expect(page.getByRole('button', { name: '重修选课', exact: true })).toBeEnabled()
  await expect(page.getByRole('button', { name: '选择课程', exact: true })).toBeDisabled()
  await panel.locator('.el-select').click()
  await page.getByRole('option', { name: /替代班/ }).click()
  await expect(panel).toContainText('替代候选')
  await expect(panel).toContainText('其他批次X')
  await expect(panel).not.toContainText('其他批次Z')
  await switchLanguage(page, true)
  await expect(panel).toContainText('Possible substitute')
  await switchLanguage(page, false)
  await expect(panel).toContainText('替代候选')
})

test('student previews a class and joins the waitlist when full', async ({ page }) => {
  await moduleSession(page, 'Student')
  const root = '**/api/course-selections/'
  await page.route(root + 'rounds', route => route.fulfill({ json: [{
    id: 'spring', academicTermId: 'term', name: '春季', status: 'Open', isAvailableNow: true, maxCredits: 30,
  }] }))
  const writes: unknown[] = []
  await page.route(root + 'student/options*', route => route.fulfill({ json: { offerings: [{
    id: 'lab', courseName: '实验课', courseCode: 'LAB', taskNumber: '01', teacherNames: [], credits: 2,
    capacity: 10, enrolledCount: 10, enrollmentStatus: writes.length ? 'Waitlisted' : 'None',
    schedules: [{ dayOfWeek: 1, startPeriod: 1, periodCount: 2, startWeek: 1, endWeek: 16, weekPattern: 'All' }],
  }] } }))
  await page.route(root + 'student/waitlist', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { position: 1 } })
  })
  await page.goto('/course-selections')
  await page.getByRole('button', { name: '课表试排' }).click()
  await expect(page.locator('.offering-ticket.previewing')).toContainText('实验课')
  await page.getByRole('button', { name: '加入候补' }).click()
  await expect(page.locator('.offering-ticket.waitlisted')).toBeVisible()
  expect(writes).toEqual([{ offeringId: 'lab' }])
})

test('student confirms a class swap and sees the refreshed seat on mobile', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await moduleSession(page, 'Student')
  const root = '**/api/course-selections/'
  await page.route(root + 'rounds', route => route.fulfill({ json: [{
    id: 'spring', academicTermId: 'term', name: '春季', status: 'Open', isAvailableNow: true, maxCredits: 2,
  }] }))
  const writes: unknown[] = []
  const active = () => writes.length ? 'B' : 'A'
  await page.route(root + 'student/options*', route => route.fulfill({ json: {
    offerings: ['A', 'B'].map(id => ({
      id, courseName: '程序设计', courseCode: 'CS', taskNumber: id, teacherNames: ['张老师'],
      capacity: 10, enrolledCount: 4, credits: 2, isFlexible: true, schedules: [],
      enrollmentStatus: active() === id ? 'Enrolled' : 'None',
    })),
  } }))
  await page.route(root + 'student/enrollments?*', route => route.fulfill({ json: [
    { id: 'original', courseSelectionOfferingId: active(), status: 'Enrolled' },
  ] }))
  await page.route(root + 'student/enrollments/original/swap', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 201, json: {} })
  })
  await page.goto('/course-selections')
  await page.getByRole('button', { name: '换课', exact: true }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').click()
  await page.getByRole('option', { name: /程序设计.*B/ }).click()
  await expect(dialog).toContainText('换出 · 程序设计 (A)')
  await expect(dialog).toContainText('换入 · 程序设计 (B)')
  await dialog.getByRole('button', { name: '确认换课' }).click()
  await expect(page.locator('.offering-ticket.selected')).toContainText('B')
  expect(writes).toEqual([{ offeringId: 'B' }])
})

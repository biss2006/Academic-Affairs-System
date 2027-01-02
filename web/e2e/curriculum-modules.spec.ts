import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('curriculum manager saves a new course group', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/curriculum-plans/filter-options', route => route.fulfill({ json: { colleges: [], majors: [], grades: [] } }))
  await page.route('**/api/curriculum-plans?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const writes: unknown[] = []
  await page.route('**/api/course-groups', route => {
    if (route.request().method() === 'POST') {
      writes.push(route.request().postDataJSON())
      return route.fulfill({ json: { id: 'group' } })
    }
    return route.fulfill({ json: writes.length ? [{ id: 'group', code: 'CS', name: '实践', courses: [] }] : [] })
  })
  await page.goto('/curriculum')
  await page.getByRole('button', { name: '课程组', exact: true }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('input').nth(0).fill('CS')
  await dialog.locator('input').nth(1).fill('实践')
  await dialog.getByRole('button', { name: '保存课程组' }).click()
  await expect(dialog.locator('aside')).toContainText('实践')
  expect(writes).toEqual([{ code: 'CS', name: '实践', description: '' }])
})

test('student navigates from curriculum to a simulation and applies the next term suggestion', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.graduation')
  const student = { name: '测试学生', enrollmentYear: 2025, studentNumber: '001' }
  const course = { courseId: 'lab', courseName: '实践课', courseCode: 'LAB', credits: 2, prerequisites: [], moduleName: '实践' }
  await page.route('**/api/student/curriculum-plan', route => route.fulfill({ json: { student, plan: null } }))
  await page.route('**/api/student/academic-planning', route => route.fulfill({ json: {
    student, plan: { name: '方案', nextSemester: 2 }, courses: [course], nextSemesterSuggestion: [course],
    terms: [{ semester: 2, label: '第二学期' }], baseline: {}, assumptions: [],
  } }))
  const simulations: unknown[] = []
  await page.route('**/api/student/academic-planning/simulate', route => {
    simulations.push(route.request().postDataJSON())
    return route.fulfill({ json: { termSummaries: [], conflicts: [], warnings: [] } })
  })
  await page.goto('/my-curriculum')
  await expect(page.locator('.student-plan-head')).toContainText(student.name)
  await page.locator('.curriculum-ledger-page .page-actions button').first().click()
  await expect.poll(() => simulations.length).toBe(1)
  await page.getByRole('button', { name: '采用下学期建议' }).click()
  await expect.poll(() => simulations.at(-1)).toEqual({ terms: [{ semester: 2, courseIds: ['lab'] }] })
  await expect(page.locator('.scheduled-courses')).toContainText('实践课')
})

test('planned semester matches by ID, previews conflicts, and never enrolls without a click', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await moduleSession(page, 'Student', 'mingxu.graduation')
  const courses = ['A', 'B', 'C'].map(courseId => ({
    courseId, courseName: '课程' + courseId, courseCode: courseId, type: 'Required', status: 'NotStarted',
    credits: 2, moduleName: '基础', prerequisites: [], recommendedSemester: 2,
  }))
  await page.route('**/api/student/academic-planning', route => route.fulfill({ json: {
    student: { name: '规划学生', enrollmentYear: 2025 }, plan: { id: 'plan', name: '方案', nextSemester: 2 },
    courses, nextSemesterSuggestion: courses, terms: [{ semester: 2, label: '第二学期' }],
    termMap: [{ semester: 2, academicTermId: 'spring' }], baseline: { creditGap: 8 }, assumptions: [],
  } }))
  await page.route('**/api/student/academic-planning/simulate', route => route.fulfill({ json: {
    termSummaries: [], conflicts: [], warnings: [],
  } }))
  const root = '**/api/course-selections/'
  const writes: unknown[] = []
  await page.route(root + 'rounds', route => route.fulfill({ json: ['current', 'spring'].map(id => ({
    id, academicTermId: id, name: id, termIsCurrent: id === 'current', status: 'Open', isAvailableNow: true, maxCredits: 3,
  })) }))
  await page.route(root + 'student/enrollments?*', route => route.fulfill({ json: [] }))
  const schedules = [{ dayOfWeek: 3, startPeriod: 1, periodCount: 2, startWeek: 1, endWeek: 10, weekPattern: 'Odd' }]
  await page.route(root + 'student/options?*', route => route.fulfill({ json: {
    offerings: ['A', 'B', 'other'].map(courseId => ({
      id: 'class-' + courseId, courseId, taskNumber: 'T-' + courseId, courseName: courseId === 'other' ? '课程C' : '课程' + courseId,
      courseCode: courseId, credits: 2, teacherNames: [], capacity: 30, enrolledCount: 5, schedules,
      enrollmentStatus: writes.length && courseId === 'A' ? 'Enrolled' : 'None',
    })),
  } }))
  await page.route(root + 'student/enrollments', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 201, json: {} })
  })
  await page.goto('/academic-planning')
  await page.getByRole('button', { name: '采用下学期建议' }).click()
  await page.getByRole('button', { name: '导入选课试排' }).click()
  await expect(page.locator('.selection-window h3')).toHaveText('spring')
  const panel = page.locator('.plan-trial')
  await expect(panel).toContainText('试排 2 个教学班')
  await expect(panel).toContainText('本批次无匹配教学班')
  await expect(panel).toContainText('与试排教学班 T-B 冲突')
  await expect(panel).toContainText('超过本批次')
  await expect(page.locator('.offering-ticket')).toHaveCount(2)
  await expect(page.locator('.timetable-course article.preview')).toHaveCount(2)
  expect(writes).toEqual([])
  await page.locator('.offering-ticket').filter({ hasText: 'T-A' }).getByRole('button', { name: '选择课程' }).click()
  await expect(page.locator('.offering-ticket.selected')).toContainText('T-A')
  expect(writes).toEqual([{ offeringId: 'class-A' }])
  await page.getByRole('button', { name: '返回毕业模拟' }).click()
  await expect(page.locator('.scheduled-courses')).toContainText('课程C')
})

test('curriculum creation submits the selected major and draft fields once', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/curriculum-plans/filter-options', route => route.fulfill({ json: {
    colleges: [], majors: [{ id: 'cs', name: 'Computer Science' }], grades: [],
  } }))
  await page.route('**/api/curriculum-plans?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  const writes: unknown[] = []
  await page.route('**/api/curriculum-plans', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { id: 'new' } })
  })
  await page.goto('/curriculum')
  await page.getByRole('button', { name: '新建方案' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').click()
  await page.getByRole('option', { name: 'Computer Science' }).click()
  await dialog.locator('.el-form-item').nth(1).locator('input').fill('New draft')
  await dialog.locator('.el-dialog__footer .el-button--primary').click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([expect.objectContaining({ majorId: 'cs', name: 'New draft', totalCredits: 160 })])
})

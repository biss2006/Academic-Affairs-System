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

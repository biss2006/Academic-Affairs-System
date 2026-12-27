import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

const course = { id: 'design', code: 'D01', name: '设计基础', credits: 2, collegeName: '学院' }
const teacher = { id: 't1', teacherNumber: 'T01', name: '教师甲', collegeName: '学院' }

for (const role of ['Teacher', 'SuperAdmin']) {
  test(role + ' saves the correct course eligibility request', async ({ page }) => {
    const applying = role === 'Teacher'
    await moduleSession(page, role)
    await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
    await page.route('**/api/base-data/terms', route => route.fulfill({ json: [{ id: 'term', name: '春季', isCurrent: true }] }))
    const root = '**/api/teacher-course-applications/'
    await page.route(root + (applying ? 'course-options' : 'assignment-options'), route => route.fulfill({
      json: applying ? [course] : { courses: [course], teachers: [teacher] },
    }))
    const saves: unknown[] = []
    await page.route(root + (applying ? 'mine?*' : 'reviews?*'), route => route.fulfill({ json: { items: [], total: 0 } }))
    await page.route(root + (applying ? 'mine' : 'assign'), route => {
      saves.push(route.request().postDataJSON())
      return route.fulfill({ json: {} })
    })
    await page.goto('/teaching-preferences')
    await page.getByRole('button', { name: applying ? '申报课程' : '直接分配教师' }).click()
    const dialog = page.getByRole('dialog')
    if (!applying) {
      await dialog.locator('.el-select').nth(1).click()
      await page.getByRole('option', { name: /教师甲/ }).click()
    }
    await dialog.locator('.el-select').last().click()
    await page.getByRole('option', { name: /设计基础/ }).click()
    await dialog.locator('textarea').fill('设计实践')
    await dialog.locator('.el-dialog__footer .el-button--primary').click()
    await expect.poll(() => saves).toEqual([{
      academicTermId: 'term', courseId: course.id,
      ...(applying ? { statement: '设计实践' } : { teacherId: teacher.id, comment: '设计实践' }),
    }])
  })
}

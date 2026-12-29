import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('student scores the selected task and sees the refreshed status', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.evaluations')
  const task = { id: 'design', courseName: '设计基础', teacherNames: ['教师甲'], taskNumber: '01' }
  const saves: unknown[] = []
  await page.route('**/api/evaluations/my-tasks', route => route.fulfill({ json: {
    tasks: [{ ...task, teachingTaskId: task.id, isEvaluated: saves.length > 0 }],
  } }))
  await page.route('**/api/evaluations/tasks/design/form', route => route.fulfill({ json: {
    task, setupId: 'setup', dimensions: [{ id: 'content', name: '教学内容', maxScore: 100 }],
  } }))
  await page.route('**/api/evaluations/tasks/design/submit', route => {
    saves.push(route.request().postDataJSON())
    return route.fulfill({ json: {} })
  })
  await page.goto('/evaluations')
  await page.locator('.eval-task-card button').click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('slider').press('ArrowRight')
  await dialog.locator('.el-dialog__footer .el-button--primary').click()
  await expect(page.locator('.eval-task-action .el-tag')).toBeVisible()
  expect(saves).toEqual([{ setupId: 'setup', scores: [{ dimensionId: 'content', score: 81 }] }])
})

test('teacher improvement plan lists only own classes and submits an empty due date as null', async ({ page }) => {
  await moduleSession(page, 'Teacher', 'mingxu.evaluations')
  await page.route('**/api/evaluations/closure/tasks', route => route.fulfill({ json: [
    { id: 'mine', courseName: 'Studio', taskNumber: 'A', isMyTeaching: true },
    { id: 'other', courseName: 'History', taskNumber: 'B', isMyTeaching: false },
  ] }))
  const writes: unknown[] = []
  await page.route('**/api/evaluations/closure/plans', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/evaluations')
  await expect(page.getByText('Studio', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: '新建计划' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').click()
  await expect(page.getByRole('option', { name: /History/ })).toHaveCount(0)
  await page.getByRole('option', { name: /Studio/ }).click()
  await dialog.locator('textarea').first().fill('Feedback')
  await dialog.locator('textarea').last().fill('Weekly review')
  await dialog.getByRole('button', { name: '提交计划' }).click()
  await expect.poll(() => writes).toEqual([{
    teachingTaskId: 'mine', problemSummary: 'Feedback', actions: 'Weekly review', dueDate: null,
  }])
})

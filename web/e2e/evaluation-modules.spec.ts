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

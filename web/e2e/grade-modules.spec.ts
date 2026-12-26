import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

test('student transcript retains component scores and opens the correct appeal', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/grades/student/transcript*', route => route.fulfill({ json: {
    student: { name: '测试学生', studentNumber: '1001' },
    records: [{ id: 'record', gradeSheetId: 'sheet', courseName: '课程测试', credits: 2, gradePoint: 3.5,
      evaluationMethod: 'Percentage', examStatus: 'Normal', totalScore: 85, regularWeight: 40, regularScore: 70,
      finalWeight: 60, finalScore: 95, isPassed: true }],
  } }))
  await page.goto('/grades')
  await expect(page.locator('.transcript-ribbon')).toContainText('3.50')
  await switchLanguage(page, true)
  await expect(page.locator('.grade-formula')).toContainText('70')
  await switchLanguage(page, false)
  await page.locator('.transcript-result button').click()
  await expect(page.getByRole('dialog')).toContainText('课程测试')
})

test('creating a grade sheet posts only the selected task and valid weights', async ({ page }) => {
  await moduleSession(page, 'Teacher')
  const requests: unknown[] = []
  await page.route('**/api/grades/sheets*', route => {
    if (route.request().method() === 'POST') {
      requests.push(route.request().postDataJSON())
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({ json: { items: [{ id: 'task', courseName: '课程测试', classNames: [], teacherNames: [] }], total: 1 } })
  })
  await page.goto('/grades')
  await page.getByRole('button', { name: /课程测试.*未建册/ }).click()
  await page.getByRole('button', { name: '建立成绩登记册' }).click()
  const dialog = page.getByRole('dialog')
  const weight = dialog.getByRole('spinbutton').first()
  await weight.fill('50')
  await weight.blur()
  const submit = dialog.getByRole('button', { name: '建立登记册' })
  await expect(submit).toBeDisabled()
  await weight.fill('30')
  await weight.blur()
  await submit.click()
  await expect(dialog).toBeHidden()
  expect(requests).toEqual([{ teachingTaskId: 'task', regularWeight: 30, finalWeight: 70, items: [] }])
})

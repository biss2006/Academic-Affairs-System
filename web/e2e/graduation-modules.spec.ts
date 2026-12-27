import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

for (const [path, conclusion] of [['graduation-audits', 'Ineligible'], ['degree-awards', 'NotGranted']]) {
  test(path + ' rejects short comments and saves the correct review', async ({ page }) => {
    await moduleSession(page, 'SuperAdmin', 'mingxu.graduation')
    await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
    const root = '**/api/' + path
    const row = { id: 'result', studentNumber: '001', name: '测试学生', earnedCredits: 80, requiredCredits: 100,
      averageGradePoint: 2, conclusion, calculatedConclusion: conclusion }
    const batch = { id: 'batch', name: '审核批次', status: 'Draft', calculationStatus: 'Succeeded',
      graduationYear: 2030, enrollmentYear: 2026, resultCount: 1, results: { items: [row], total: 1 } }
    await page.route(root + '/batches', route => route.fulfill({ json: [batch] }))
    await page.route(root + '/batches/batch*', route => route.fulfill({ json: batch }))
    const writes: unknown[] = []
    await page.route(root + '/results/result', route => {
      writes.push(route.request().postDataJSON())
      return route.fulfill({ status: 204 })
    })
    await page.goto('/' + path)
    await page.getByRole('button', { name: '人工复核', exact: true }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('测试学生')
    const save = dialog.getByRole('button', { name: '保存复核结论' })
    await dialog.locator('textarea').fill('短')
    await save.click()
    await expect(page.getByText(/复核意见至少填写/)).toBeVisible()
    expect(writes).toHaveLength(0)
    await dialog.locator('textarea').fill('已核对审核材料')
    await save.click()
    await expect(dialog).toHaveCount(0)
    expect(writes).toEqual([{ conclusion, comment: '已核对审核材料' }])
  })
}

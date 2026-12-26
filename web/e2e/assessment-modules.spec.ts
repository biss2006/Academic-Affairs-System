import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

const batches = '**/api/comprehensive-assessments/batches'
const scheduledAt = '2026-03-01T08:00:00'
test.beforeEach(async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.comprehensive-assessment')
  await page.route(batches, route => route.fulfill({ json: [{
    id: 'spring', name: '春季综测', status: 'Draft', resultCount: 1, liveCalculatedAt: scheduledAt,
    scheduleNodes: [{ id: 'start', nodeType: 'PlanPublish', status: 'Completed', scheduledAt }],
    dimensionLocks: [],
  }] }))
  await page.route(batches + '/spring/result-filter-options', route => route.fulfill({
    json: { grades: [2025], colleges: [], majors: [], classes: [] },
  }))
})

test('final review supersedes a pending estimate and exports the applied filters', async ({ page }) => {
  const live = batches + '/spring/live-results?*'
  const { promise: delayed, resolve: release } = Promise.withResolvers<void>()
  await page.route(live, async route => {
    await delayed
    await route.fulfill({ json: { items: [{ name: '旧估算' }], total: 1 } })
  })
  await page.route(batches + '/spring/results?*', route => {
    const params = new URL(route.request().url()).searchParams
    const name = params.get('grade') === '2025' ? '筛选结果' : '正式名单'
    return route.fulfill({ json: { items: [{ name, totalScore: 90 }], total: 1 } })
  })
  const exports: URLSearchParams[] = []
  await page.route(batches + '/spring/export.xlsx?*', route => {
    const params = new URL(route.request().url()).searchParams
    exports.push(params)
    return params.has('columnsOnly') ? route.fulfill({ json: ['姓名', '总分'] }) : route.fulfill({ body: 'test' })
  })
  await page.goto('/comprehensive-assessments')
  const started = page.waitForRequest(live)
  await page.getByRole('button', { name: '查看实时结果' }).click()
  await started
  const cancelled = page.waitForEvent('requestfailed', req => req.url().includes('/live-results?'))
  await page.getByRole('button', { name: '查看正式结果' }).click()
  await cancelled
  release()
  const panel = page.locator('.result-review')
  await expect(panel).toContainText('正式名单')
  await panel.locator('.el-select').first().click()
  await page.getByRole('option', { name: /2025/ }).click()
  await panel.getByRole('button', { name: '应用筛选' }).click()
  await expect(panel).toContainText('筛选结果')
  await panel.getByRole('button', { name: '导出当前筛选' }).click()
  const download = page.waitForEvent('download')
  await page.getByRole('dialog').getByRole('button', { name: '导出结果', exact: true }).click()
  expect((await download).suggestedFilename()).toContain('春季综测')
  expect(exports.map(p => p.get('grade'))).toEqual(['2025', '2025'])
  expect(exports.every(p => !p.has('page'))).toBe(true)
})

test('completed schedule nodes stay disabled and retain their value on save', async ({ page }) => {
  const writes: unknown[] = []
  await page.route(batches + '/spring/schedule', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments')
  await page.getByRole('button', { name: '调整节点' }).click()
  const dialog = page.getByRole('dialog')
  const dates = dialog.locator('.schedule-form input')
  await expect(dates.first()).toBeDisabled()
  await expect(dates.nth(1)).toBeEnabled()
  await switchLanguage(page, true)
  await expect(dates.first()).toBeDisabled()
  await switchLanguage(page, false)
  await dialog.getByRole('button', { name: '保存调整' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ nodes: [{ nodeType: 1, scheduledAt, executionMode: 1 }], dimensionLocks: [] }])
})

import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

for (const manage of [false, true]) {
  test(`operations recovery with manage permission ${manage}`, async ({ page }) => {
    const permissions = ['system.operations.view']
    if (manage) permissions.push('system.operations.manage')
    const user = { id: 'operator', userName: 'operator', displayName: 'Operator', roles: ['AcademicAdmin'], permissions, effectiveDataScope: 'All' }
    await page.addInitScript(value => {
      localStorage.setItem('jiaowu_token', 'test-token')
      localStorage.setItem('jiaowu_user', JSON.stringify(value))
      localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
      localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
    }, user)
    let requests = 0
    const writes: unknown[] = []
    let drilled = false
    await page.route(url => url.pathname.startsWith('/api/'), route => {
      const path = new URL(route.request().url()).pathname
      if (path === '/api/auth/me') return route.fulfill({ json: user })
      if (path === '/api/operations/jobs/recover-expired' && route.request().method() === 'POST') {
        requests++
        return route.fulfill({ json: 2 })
      }
      if (path === '/api/operations/backups') {
        if (route.request().method() === 'POST') {
          writes.push(route.request().postDataJSON())
          return route.fulfill({ status: 204 })
        }
        return route.fulfill({ json: [{
          id: 'test', fileName: 'sample.db', provider: 'SQLite', sizeBytes: 2048,
          sha256: '0123456789'.repeat(6), createdAt: '2026-01-01T00:00:00Z',
          lastDrillSucceeded: drilled ? true : undefined,
        }] })
      }
      if (path === '/api/operations/backups/test/restore-drill' && route.request().method() === 'POST') {
        writes.push(route.request().postDataJSON())
        drilled = true
        return route.fulfill({ json: { succeeded: true, detail: 'OK' } })
      }
      if (path === '/api/operations/summary') return route.fulfill({ json: {
        health: {
          overallStatus: 'warning', components: [],
          backlog: { pending: requests ? 5 : 3, deferredPending: 1, nextRetryAt: '2030-01-01T10:00:00Z',
            publishing: 0, published: 0, processing: requests ? 0 : 2, expiredLeases: requests ? 0 : 2 },
        },
        counters: { criticalAlerts: 0, auditEvents24Hours: 0 }, alerts: [],
      } })
      if (path === '/api/operations/performance') return route.fulfill({ json: { timeline: [], endpoints: [], slowQueries: [] } })
      if (path === '/api/operations/failed-jobs') return route.fulfill({ json: {
        items: [{ id: 'job1', context: 'Test export', processingAttempts: 2, errorMessage: 'Test failure' }], total: 1,
      } })
      if (path === '/api/operations/audit-logs')
        return route.fulfill({ json: { items: [], total: 0 } })
      return route.fulfill({ json: [] })
    })
    await page.goto('/operations')
    const panel = page.locator('.queue-status')
    await expect(panel).toContainText('租约过期 2')
    const recover = panel.getByRole('button', { name: '回收过期租约' })
    await page.locator('.ledger-tabs button').last().click()
    await expect(page.locator('.job-row')).toContainText('Test export')
    await page.locator('.ledger-tabs button').first().click()
    await expect(page.locator('.ledger-content .el-table')).toBeVisible()
    const backup = page.locator('.backup-panel')
    await expect(backup).toContainText('sample.db')
    const create = backup.getByRole('button', { name: '创建备份' })
    const drill = backup.getByRole('button', { name: '运行恢复演练' })
    if (!manage) {
      await expect(create).toHaveCount(0)
      await expect(drill).toHaveCount(0)
      await expect(recover).toHaveCount(0)
      return
    }
    await page.getByRole('combobox', { name: '语言', exact: true }).press('ArrowDown')
    await page.getByRole('option', { name: 'English', exact: true }).click()
    await expect(panel).toContainText('Expired leases 2')
    await expect(backup).toContainText('Run restore drill')
    await page.getByRole('combobox', { name: 'Language', exact: true }).press('ArrowDown')
    await page.getByRole('option', { name: '简体中文', exact: true }).click()
    await page.setViewportSize({ width: 390, height: 844 })
    await recover.click()
    await page.getByRole('button', { name: '取消', exact: true }).click()
    expect(requests).toBe(0)
    await recover.click()
    await page.getByRole('button', { name: '确认回收', exact: true }).click()
    await expect(panel).toContainText('租约过期 0')
    await expect(recover).toHaveCount(0)
    expect(requests).toBe(1)

    const box = page.locator('.el-message-box')
    await create.click()
    await box.locator('input').fill('x'.repeat(201))
    await box.getByRole('button', { name: '开始备份' }).click()
    await expect(box).toContainText('说明不能超过 200 字')
    expect(writes).toEqual([])
    await box.locator('input').fill('  before release  ')
    await box.getByRole('button', { name: '开始备份' }).click()
    await expect.poll(() => writes).toEqual([{ note: 'before release' }])
    await drill.click()
    await expect(box).toContainText('sample.db')
    await box.getByRole('button', { name: '取消' }).click()
    expect(writes).toHaveLength(1)
    await drill.click()
    await box.getByRole('button', { name: '开始隔离演练' }).click()
    await expect(backup).toContainText('演练通过')
    expect(writes).toEqual([{ note: 'before release' }, { confirmation: 'RESTORE_DRILL' }])
  })
}

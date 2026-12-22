import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

for (const path of ['graduation-audits', 'degree-awards']) {
  test(`${path} protects queued and failed calculations and refreshes localized details`, async ({ page }) => {
    const user = { id: 'manager', userName: 'admin', displayName: '教务', roles: ['AcademicAdmin'], permissions: [], effectiveDataScope: 'All' }
    await page.addInitScript(value => {
      localStorage.setItem('jiaowu_token', 'test-token')
      localStorage.setItem('jiaowu_user', JSON.stringify(value))
      localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
      localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
    }, user)
    const batch = {
      id: 'batch', name: '2030 届审核', graduationYear: 2030, enrollmentYear: 2026, degreeName: '理学',
      status: 'Draft', calculationStatus: 'Queued', results: { items: [], total: 0 },
    }
    await page.route(url => url.pathname.startsWith('/api/'), route => {
      const url = new URL(route.request().url()).pathname
      const english = route.request().headers()['accept-language']?.startsWith('en')
      if (url === '/api/auth/me') return route.fulfill({ json: user })
      if (url === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
      if (url === `/api/${path}/batches`) return route.fulfill({ json: [batch] })
      if (url === `/api/${path}/batches/batch`) return route.fulfill({ json: {
        ...batch, calculationError: english ? 'Resubmit the calculation.' : '请重新提交计算。',
      } })
      return route.fulfill({ json: [] })
    })
    await page.goto('/' + path)
    const button = (name: string) => page.getByRole('button', { name, exact: true })
    await expect(button('发布结果')).toBeDisabled()
    await expect(button('重新计算')).toBeDisabled()
    batch.calculationStatus = 'Failed'
    await button('刷新').click()
    await expect(page.getByText('请重新提交计算。')).toBeVisible()
    await expect(button('发布结果')).toBeDisabled()
    await expect(button('重新计算')).toBeEnabled()
    await page.getByRole('combobox', { name: '语言', exact: true }).press('ArrowDown')
    await page.getByRole('option', { name: 'English', exact: true }).click()
    await expect(page.getByText('Resubmit the calculation.')).toBeVisible()
    await page.getByRole('combobox', { name: 'Language', exact: true }).press('ArrowDown')
    await page.getByRole('option', { name: '简体中文', exact: true }).click()
    await expect(page.getByText('请重新提交计算。')).toBeVisible()
    batch.calculationStatus = 'Succeeded'
    await button('刷新').click()
    await expect(button('发布结果')).toBeEnabled()
  })
}

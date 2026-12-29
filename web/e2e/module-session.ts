import type { Page } from '@playwright/test'

export async function moduleSession(page: Page, role: string, pluginId?: string, permissions: string[] = []) {
  const user = { id: 'viewer', userName: 'viewer', displayName: '测试用户', roles: [role],
    permissions, effectiveDataScope: role === 'SuperAdmin' ? 'All' : 'Self' }
  await page.addInitScript(value => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(value))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route('**/api/**', route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/auth/me') return route.fulfill({ json: user })
    if (path === '/api/plugins/runtime' && pluginId)
      return route.fulfill({ json: [{ id: pluginId, isEnabled: true, navigationPaths: [], capabilities: [] }] })
    return route.fulfill({ json: [] })
  })
}

export async function switchLanguage(page: Page, english: boolean) {
  await page.getByRole('combobox', { name: english ? '语言' : 'Language', exact: true }).press('ArrowDown')
  await page.getByRole('option', { name: english ? 'English' : '简体中文', exact: true }).click()
}

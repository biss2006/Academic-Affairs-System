import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('activation opens without a session and incomplete SSO links return to login', async ({ page }) => {
  await page.route('**/api/**', route => route.fulfill({ json: { enabled: false, colleges: [], majors: [], classes: [] } }))
  await page.goto('/activate')
  await expect(page.locator('.activation-page h1')).toBeVisible()
  for (const path of ['/sso/callback', '/sso/bind']) {
    await page.goto(path)
    await expect(page).toHaveURL(/\/login\?ssoError=authentication_failed$/)
    await expect(page.locator('.login-page h2').first()).toBeVisible()
  }
})

test('authorized administrator can open identity, settings, license and data quality pages', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', undefined, ['identity.users.manage'])
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  for (const [path, heading] of [
    ['/users', '.page-intro h2'],
    ['/business-settings', '.settings-page h1'],
    ['/licenses', '.license-page h1'],
    ['/data-quality', '.page-shell h1'],
  ]) {
    await page.goto(path)
    await expect(page.locator(heading).first()).toBeVisible()
    expect(new URL(page.url()).pathname).toBe(path)
  }
})

test('an administrator without user management permission returns to the dashboard', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.goto('/users')
  await expect(page).toHaveURL(/\/dashboard$/)
})

test('role editing blocks incomplete assignments and preserves the next counselor’s classes', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', undefined, ['identity.users.manage'])
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  const items = ['Alex', 'Blair'].map(id => ({
    id, userName: id, displayName: id, isEnabled: true, roles: ['Counselor'], collegeId: 'college',
  }))
  await page.route('**/api/users?*', route => route.fulfill({ json: { items, total: items.length } }))
  await page.route('**/api/users/roles', route => route.fulfill({ json: [
    { name: 'Counselor', dataScope: 'Class', description: 'Advisor', permissions: [] },
  ] }))
  await page.route('**/api/users/counselor-class-options*', route => route.fulfill({ json: { items: [] } }))
  await page.route('**/api/users/Alex/counselor-classes', route => route.fulfill({ status: 503, json: {} }))
  await page.route('**/api/users/Blair/counselor-classes', route => route.fulfill({ json: [
    { id: 'class-b', name: 'Studio B', grade: 2026, majorName: 'Design' },
  ] }))
  const writes: unknown[] = []
  await page.route('**/api/users/Blair/roles', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/users')
  const edit = page.getByRole('button', { name: '调整角色' })
  const dialog = page.getByRole('dialog')
  const save = dialog.getByRole('button', { name: '保存角色' })
  const failed = page.waitForResponse('**/api/users/Alex/counselor-classes')
  await edit.first().click()
  await failed
  await expect(save).toBeDisabled()
  await dialog.locator('.el-dialog__footer button').first().click()
  await expect(dialog).toBeHidden()
  await edit.last().click()
  await save.click()
  await expect.poll(() => writes).toEqual([expect.objectContaining({
    roles: ['Counselor'], counselorClassIds: ['class-b'],
  })])
})

test('online activation refreshes the license status without requiring a returned code', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: false, machineCode: 'test-machine' } }))
  await page.route('**/api/licenses/online-activate', route => route.fulfill({ json: {
    isLicensed: true, isExpired: false, machineCode: 'test-machine',
    expiresAt: '2035-01-01T00:00:00Z', maintenanceOrganization: 'Example Campus',
  } }))
  await page.goto('/licenses')
  const panel = page.locator('.license-page')
  await expect(panel.locator('.machine-code')).toHaveText('test-machine')
  await panel.locator('input[maxlength="200"]').fill('Example Campus')
  await panel.locator('.el-card').filter({ has: page.locator('.online-options') }).getByRole('button').click()
  await expect(panel.locator('strong')).toHaveText('Example Campus')
  await expect(panel.locator('textarea')).toHaveValue('')
})

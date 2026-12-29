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

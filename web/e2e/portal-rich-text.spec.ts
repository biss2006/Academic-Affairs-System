import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

test('portal renders rich content safely and keeps legacy text literal', async ({ page }) => {
  let rich = true
  await page.route('**/api/portal-announcements/*', route => route.fulfill({ json: {
    id: 'a3ffb9f0-51ca-44f4-98b3-93519328dfd8', title: 'Test', category: 'General', publisher: 'Office', createdAt: '2026-12-12T00:00:00Z',
    isRichText: rich, content: rich ? '<p><strong>Formatted</strong><img src=x onerror="window.bad=1"><span style="color:red;position:fixed;z-index:9999">Color</span></p><script>window.bad=1</script>' : 'A < B\nSecond line',
  } }))
  await page.goto('/announcements/a3ffb9f0-51ca-44f4-98b3-93519328dfd8')
  await page.locator('.locale-switcher .el-select__wrapper').click()
  await page.getByRole('option', { name: 'English' }).click()
  await expect(page.getByRole('heading', { name: 'Academic information and services' })).toBeVisible()
  await page.locator('.locale-switcher .el-select__wrapper').click()
  await page.getByRole('option', { name: '简体中文' }).click()
  await expect(page.locator('.rich-message-content strong')).toHaveText('Formatted')
  await expect(page.locator('.rich-message-content script')).toHaveCount(0)
  await expect(page.locator('.rich-message-content img')).not.toHaveAttribute('onerror', /.+/)
  await expect(page.locator('.rich-message-content span')).not.toHaveAttribute('style', /position|z-index/)
  expect(await page.evaluate(() => Reflect.get(window, 'bad'))).toBeUndefined()
  rich = false
  await page.reload()
  await expect(page.locator('.plain-message-content')).toHaveText('A < B\nSecond line')
})

test('administrator opens full editor and saves formatted content', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_last_activity_at', String(Date.now()))
    localStorage.setItem('jiaowu_user', JSON.stringify({ id: 'admin', userName: 'admin', displayName: 'Admin', roles: ['SuperAdmin'], permissions: [], effectiveDataScope: 'All' }))
  })
  await page.route('**/api/notifications/unread-count', route => route.fulfill({ json: { count: 0 } }))
  await page.route('**/api/plugins/runtime', route => route.fulfill({ json: [] }))
  await page.route('**/api/auth/me', route => route.fulfill({ json: { id: 'admin', userName: 'admin', displayName: 'Admin', roles: ['SuperAdmin'], permissions: [], effectiveDataScope: 'All' } }))
  await page.route('**/api/portal-announcements/manage*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.route('**/api/portal-announcements', route => route.fulfill({ json: { id: '1' } }))
  await page.goto('/portal-management')
  await page.getByRole('button', { name: '新建公告' }).click()
  await expect(page.locator('.ck-editor__editable')).toBeVisible()
  await expect(page.locator('.ck-toolbar')).toBeVisible()
  await expect(page.locator('.ck-toolbar')).toContainText('字体')
  await page.locator('.ck-toolbar').getByRole('button', { name: /插入图片/ }).click()
  await expect(page.getByRole('textbox', { name: '通过URL地址插入图片' })).toBeVisible()
  await page.keyboard.press('Escape')
  await page.locator('.ck-editor__editable').fill('Test content')
  await expect(page.locator('.ck-editor__editable')).toContainText('Test content')
  await page.locator('.el-dialog .el-input__inner').nth(0).fill('Title')
  await page.locator('.el-dialog .el-input__inner').nth(1).fill('Office')
  const submitted = page.waitForRequest(request => request.url().endsWith('/api/portal-announcements') && request.method() === 'POST')
  await page.getByRole('button', { name: '保存', exact: true }).click()
  const payload = (await submitted).postDataJSON()
  expect(payload.isRichText).toBe(true)
  expect(payload.content).toContain('Test content')
})

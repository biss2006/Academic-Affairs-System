import { expect, test } from '@playwright/test'

test('public portal shows announcements and supports language switching', async ({ page, request }) => {
  await page.route('**/api/portal-announcements?*', route => route.fulfill({ json: { items: [{ id: 'a3ffb9f0-51ca-44f4-98b3-93519328dfd8', title: '公开测试公告', category: 'General', publisher: '教务处', createdAt: '2026-12-12T00:00:00Z' }], total: 1 } }))
  await page.route('**/api/portal-announcements/a3ffb9f0-51ca-44f4-98b3-93519328dfd8', route => route.fulfill({ json: { id: 'a3ffb9f0-51ca-44f4-98b3-93519328dfd8', title: '公开测试公告', content: '公告正文', category: 'General', publisher: '教务处', createdAt: '2026-12-12T00:00:00Z' } }))
  await page.goto('/')
  await expect(page.getByRole('heading', { name: '教务信息与服务门户' })).toBeVisible()
  await page.getByRole('link', { name: /公开测试公告/ }).click()
  await expect(page.getByText('公告正文')).toBeVisible()
  await page.locator('.locale-switcher .el-select__wrapper').click()
  await page.getByRole('option', { name: 'English' }).click()
  await expect(page.getByRole('heading', { name: 'Academic information and services' })).toBeVisible()
  await page.locator('.locale-switcher .el-select__wrapper').click()
  await page.getByRole('option', { name: '简体中文' }).click()
  await expect(page.getByRole('heading', { name: '教务信息与服务门户' })).toBeVisible()
  expect((await request.get('/api/portal-announcements/manage')).status()).toBe(401)
})

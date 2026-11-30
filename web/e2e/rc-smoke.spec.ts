import { expect, test } from '@playwright/test'

test('health endpoint reports a live process', async ({ request }) => {
  const response = await request.get('/health/live')
  expect(response.ok()).toBeTruthy()
  await expect(response.json()).resolves.toMatchObject({ status: 'healthy' })
})

test('login renders branding, credentials and a live captcha challenge', async ({ page }) => {
  await page.goto('/login')
  await expect(page.getByRole('heading', { name: '登录教务工作台' })).toBeVisible()
  await expect(page.getByLabel('验证码')).toBeVisible()
  await expect(page.getByRole('button', { name: '进入工作台' })).toBeDisabled()
  await expect(page.getByRole('link', { name: /无需登录/ })).toBeVisible()
})

test('language selection persists across public authentication pages', async ({ page }) => {
  await page.goto('/login')
  await page.locator('.locale-switcher .el-select__wrapper').click()
  await page.getByRole('option', { name: 'English' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('lang', 'en-US')

  await page.goto('/activate')
  await expect(page.getByRole('heading', { name: 'Activate student account' })).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('lang', 'en-US')
})

test('protected routes preserve the return target when redirecting to login', async ({ page }) => {
  await page.goto('/teaching-monitoring')
  await expect(page).toHaveURL(url =>
    url.pathname === '/login' &&
    url.searchParams.get('redirect') === '/teaching-monitoring')
  await expect(page.getByRole('heading', { name: '登录教务工作台' })).toBeVisible()
})

test('public timetable stays accessible without an authenticated session', async ({ page }) => {
  await page.goto('/timetable')
  await expect(page.getByRole('heading', { name: '班级课表查询' })).toBeVisible()
  await expect(page).not.toHaveURL(/\/login/)
})

test.describe('public timetable empty state', () => {
  test.use({ serviceWorkers: 'block' })

  test('explains when no classes match the available filters', async ({ page }) => {
    await page.route('**/api/timetables/options', route => route.fulfill({ json: {
      terms: [{ id: 'term-1', name: '测试学期', isCurrent: true, hasPublishedTimetable: false }],
      colleges: [], majors: [], classes: [],
    } }))
    await page.goto('/timetable')
    await expect(page.getByText('当前筛选条件下没有可查询的行政班，请调整筛选条件。')).toBeVisible()
  })
})

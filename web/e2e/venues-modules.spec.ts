import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

const classroom = { id: 'lab', name: '实验一室', buildingName: '教学楼', code: 'A01' }

test('public classroom display expands the repair QR for its own room', async ({ page }) => {
  await page.route('**/api/**', route => route.fulfill({ json: [] }))
  await page.route('**/api/venue-displays/classrooms/lab', route => route.fulfill({ json: {
    classroom, entries: [{ startPeriod: 1, periodCount: 2, courseName: '设计基础' }], slots: [],
  } }))
  await page.goto('/venue-display/classroom/lab')
  await expect(page.locator('.course-card')).toContainText('设计基础')
  await page.locator('.repair-code').click()
  await expect(page.getByRole('dialog').locator('img')).toHaveAttribute('src', '/api/classroom-repairs/report/lab/qr')
})

test('public repair submits the fault to the scanned classroom', async ({ page }) => {
  const saves: unknown[] = []
  await page.route('**/api/**', route => route.fulfill({ json: [] }))
  await page.route('**/api/classroom-repairs/report/lab', route => {
    if (route.request().method() === 'POST') saves.push(route.request().postDataJSON())
    return route.fulfill({ json: { classroom, equipment: [] } })
  })
  await page.goto('/classroom-repairs/report/lab')
  await expect(page.locator('.report-card h1')).toContainText(classroom.name)
  await page.locator('.report-card .el-input input').first().fill('投影仪')
  await page.locator('textarea').fill('没有画面')
  await page.locator('.contact-row input').first().fill('测试用户')
  await page.locator('.contact-row input').last().fill('12345678')
  await page.locator('button[type=submit]').click()
  await expect.poll(() => saves).toEqual([expect.objectContaining({
    category: 1, classroomEquipmentId: null, faultItem: '投影仪', description: '没有画面',
  })])
})

test('manager selects the classroom display link from announcement options', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/venue-display-announcements/options', route =>
    route.fulfill({ json: { campuses: [], buildings: [], classrooms: [classroom] } }))
  await page.goto('/venue-displays')
  await page.locator('.link-grid .el-select').first().click()
  await page.getByRole('option', { name: /实验一室/ }).click()
  await expect(page.locator('.link-grid .el-input input').first()).toHaveValue(/venue-display\/classroom\/lab$/)
})

test('maintenance manager adds equipment to the selected room', async ({ page }) => {
  await moduleSession(page, 'MaintenanceAdmin', 'mingxu.campus-services')
  await page.route('**/api/classroom-repairs/classrooms', route => route.fulfill({ json: [classroom] }))
  const saves: unknown[] = []
  await page.route('**/api/classroom-repairs/classrooms/lab/equipment', route => {
    if (route.request().method() === 'POST') saves.push(route.request().postDataJSON())
    return route.fulfill({ json: [] })
  })
  await page.goto('/classroom-repairs')
  await page.getByRole('button', { name: '设备档案' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').first().click()
  await page.getByRole('option', { name: /实验一室/ }).click()
  await dialog.locator('.equipment-add .el-input input').first().fill('投影仪')
  await dialog.locator('.equipment-add button').click()
  await expect.poll(() => saves).toEqual([{ name: '投影仪', category: 1, notes: '' }])
})

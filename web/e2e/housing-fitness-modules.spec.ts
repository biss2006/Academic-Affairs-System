import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('manager creates a building with the default floor count', async ({ page }) => {
  await moduleSession(page, 'DormitoryAdmin', 'mingxu.campus-services')
  const writes: unknown[] = []
  await page.route('**/api/dormitory-services/buildings', route => {
    if (route.request().method() === 'POST') writes.push(route.request().postDataJSON())
    return route.fulfill({ json: [] })
  })
  await page.goto('/dormitory-buildings')
  await page.getByRole('button', { name: '新增楼栋' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('textbox').nth(0).fill('D01')
  await dialog.getByRole('textbox').nth(1).fill('North')
  await dialog.getByRole('button', { name: '保存' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([expect.objectContaining({ code: 'D01', name: 'North', floorCount: 6 })])
})

test('fitness batch validates the name and reloads after creation', async ({ page }) => {
  await moduleSession(page, 'PhysicalEducationAdmin', 'mingxu.physical-fitness')
  const writes: unknown[] = []
  let loads = 0
  await page.route('**/api/physical-fitness/batches*', route => {
    if (route.request().method() === 'POST') writes.push(route.request().postDataJSON())
    else loads++
    return route.fulfill({ json: { items: [], hasMore: false } })
  })
  await page.goto('/physical-fitness')
  await expect.poll(() => loads).toBe(1)
  await page.getByRole('button', { name: '新建体测批次' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: '建立批次' }).click()
  await expect(dialog).toBeVisible()
  await dialog.getByRole('textbox').first().fill('Sprint')
  await dialog.getByRole('button', { name: '建立批次' }).click()
  await expect(dialog).toBeHidden()
  await expect.poll(() => loads).toBe(2)
  expect(writes).toEqual([expect.objectContaining({ name: 'Sprint' })])
})

test('room and bed edits target the selected room in a building', async ({ page }) => {
  await moduleSession(page, 'DormitoryAdmin', 'mingxu.campus-services')
  const writes: string[] = []
  const rooms = ['101', '102'].map(roomNumber => ({
    id: 'room-' + roomNumber, roomNumber, floor: 1, genderPolicy: 'Any', capacity: 1,
    beds: [{ id: 'bed-' + roomNumber, bedNumber: roomNumber + '-A' }],
  }))
  await page.route('**/api/dormitory-services/buildings', route => route.fulfill({
    json: [{ id: 'north', name: 'North', rooms, genderPolicy: 'Any', floorCount: 1 }],
  }))
  await page.route('**/api/dormitory-services/rooms/**', route => {
    writes.push(new URL(route.request().url()).pathname)
    return route.fulfill({ status: 204 })
  })
  await page.goto('/dormitory-buildings')
  await page.locator('.building').filter({ hasText: 'North' }).click()
  const row = page.getByRole('row').filter({ hasText: '102-A' })
  const dialog = page.getByRole('dialog')
  await row.getByRole('button', { name: '编辑' }).click()
  await expect(dialog.getByRole('textbox').first()).toHaveValue('102')
  await dialog.getByRole('button', { name: '保存' }).click()
  await expect(dialog).toBeHidden()
  await row.getByRole('button', { name: '床位' }).click()
  await expect(dialog).toContainText('102-A')
  await dialog.getByRole('button', { name: '保存' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual(['/api/dormitory-services/rooms/room-102', '/api/dormitory-services/rooms/room-102/beds'])
})

test('housing overview shows occupancy and renders both charts', async ({ page }) => {
  await moduleSession(page, 'DormitoryAdmin', 'mingxu.campus-services')
  await page.route('**/api/dormitory-services/overview', route => route.fulfill({ json: {
    occupancyRate: 75, vacancyRate: 25, occupiedCount: 3, vacantCount: 1,
    buildings: [{ name: 'North', occupiedCount: 3, bedCount: 4 }],
  } }))
  await page.goto('/dormitory-overview')
  await expect(page.locator('.stats')).toContainText('75%')
  await expect(page.locator('.charts canvas')).toHaveCount(2)
  await page.setViewportSize({ width: 390, height: 844 })
  await expect(page.locator('.charts canvas').last()).toBeVisible()
})

test('fitness record cancels stale student lookups and saves missing status', async ({ page }) => {
  await moduleSession(page, 'PhysicalEducationAdmin', 'mingxu.physical-fitness')
  const batch = { id: 'spring', name: 'Spring', status: 'Draft', testDate: '2026-03-01' }
  const writes: unknown[] = []
  await page.route('**/api/physical-fitness/batches?*', route => route.fulfill({ json: { items: [batch] } }))
  await page.route('**/api/physical-fitness/batches/spring/record-filter-options', route =>
    route.fulfill({ json: { grades: [], colleges: [], majors: [], classes: [] } }))
  await page.route('**/api/physical-fitness/batches/spring/records*', route => {
    if (route.request().method() === 'PUT') writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { batch, page: { items: [] } } })
  })
  const { promise: pending, resolve: release } = Promise.withResolvers<void>()
  await page.route('**/api/physical-fitness/students/lookup*', async route => {
    const studentNumber = new URL(route.request().url()).searchParams.get('studentNumber')
    if (studentNumber === '001') await pending
    await route.fulfill({ json: { studentNumber, name: 'Student ' + studentNumber } })
  })
  await page.goto('/physical-fitness')
  await page.locator('.batch-name').first().click()
  await page.getByRole('button', { name: '新增记录' }).click()
  const dialog = page.getByRole('dialog')
  const input = dialog.getByRole('textbox').first()
  await input.fill('001')
  const first = page.waitForRequest('**/students/lookup?studentNumber=001')
  await input.blur()
  await first
  const cancelled = page.waitForEvent('requestfailed', request => request.url().endsWith('studentNumber=001'))
  try {
    await input.fill('002')
    await input.blur()
    await cancelled
    await expect(dialog.locator('.student-info')).toContainText('Student 002')
  } finally {
    release()
  }
  await dialog.locator('.el-select').first().click()
  await page.getByRole('option', { name: '缺测', exact: true }).click()
  await dialog.getByRole('button', { name: '保存特殊状态' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ records: [expect.objectContaining({ studentNumber: '002', status: 2 })] }])
})

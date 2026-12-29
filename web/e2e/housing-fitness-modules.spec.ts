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

for (const automatic of [false, true]) {
  test(automatic ? 'automatic allocation commits the preview job' : 'manual allocation commits the chosen bed', async ({ page }) => {
    await moduleSession(page, 'DormitoryAdmin', 'mingxu.campus-services')
    const writes: unknown[] = []
    const student = { id: 's1', name: 'Alex', studentNumber: '001' }
    await page.route('**/unassigned-students?*', route => route.fulfill({ json: { items: [student], total: 1 } }))
    await page.route('**/vacant-beds?*', route => route.fulfill({ json: { items: [{ id: 'b1', label: 'North 101-A' }], total: 1 } }))
    await page.route('**/allocations/preview', route => route.fulfill({ json: { jobId: 'job1' } }))
    await page.route('**/allocations/jobs/job1', route => route.fulfill({ json: {
      status: 'PreviewReady', assignments: [{ studentId: 's1', studentNumber: '001', bedId: 'b1', bedLabel: 'North 101-A' }],
    } }))
    await page.route('**/allocations/commit', route => {
      writes.push(route.request().postDataJSON())
      return route.fulfill({ status: 204 })
    })
    await page.goto('/dormitory-allocation')
    await page.getByRole('row').filter({ hasText: 'Alex' }).locator('.el-checkbox').click()
    await page.getByRole('button', { name: automatic ? /自动分配预览/ : '手动编排' }).click()
    if (!automatic) {
      await page.getByRole('button', { name: '修改', exact: true }).click()
      await page.locator('.vacant-bed-picker .el-select').last().click()
      await page.getByRole('option', { name: 'North 101-A' }).click()
      await page.getByRole('dialog').getByRole('button', { name: '保存' }).click()
    }
    await expect(page.getByRole('row').filter({ hasText: 'North 101-A' })).toBeVisible()
    await page.getByRole('button', { name: '确认入住 1 人' }).click()
    await expect.poll(() => writes).toEqual([expect.objectContaining({
      mode: automatic ? 2 : 1, ...(automatic ? { jobId: 'job1' } : {}),
      assignments: [{ studentId: 's1', bedId: 'b1' }],
    })])
  })
}

test('published hygiene batch accepts a room score but cannot be deleted', async ({ page }) => {
  await moduleSession(page, 'DormitoryAdmin', 'mingxu.campus-services')
  const writes: unknown[] = []
  await page.route('**/dormitory-hygiene/batches?*', route => route.fulfill({ json: {
    items: [{ id: 'week', name: 'Week One', inspectionDate: '2026-03-02', status: 'Published' }], total: 1,
  } }))
  await page.route('**/dormitory-hygiene/rooms?*', route => route.fulfill({ json: {
    items: [{ id: 'r1', buildingName: 'North', roomNumber: '101' }],
  } }))
  await page.route('**/batches/week/scores*', route => {
    if (route.request().method() === 'PUT') writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { scores: { items: [], total: 0 } } })
  })
  await page.goto('/dormitory-hygiene-scores')
  const row = page.getByRole('row').filter({ hasText: 'Week One' })
  await expect(row.getByRole('button', { name: '删除' })).toBeDisabled()
  await row.click()
  await page.getByRole('button', { name: '录入', exact: true }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').click()
  await page.getByRole('option', { name: /North/ }).click()
  await dialog.getByRole('spinbutton').first().fill('17')
  await dialog.getByRole('button', { name: '保存' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ scores: [expect.objectContaining({ dormitoryRoomId: 'r1', floorScore: 17, safetyScore: 20 })] }])
})

test('fitness publication uses the selected batch summary and ignores late records', async ({ page }) => {
  await moduleSession(page, 'PhysicalEducationAdmin', 'mingxu.physical-fitness')
  const batches = ['Spring', 'Fall'].map(name => ({ id: name, name, status: 'Draft', testDate: '2026-03-01' }))
  const writes: string[] = []
  const { promise: pending, resolve: release } = Promise.withResolvers<void>()
  await page.route('**/physical-fitness/batches?*', route => route.fulfill({ json: { items: batches } }))
  await page.route('**/batches/*/record-filter-options', route =>
    route.fulfill({ json: { grades: [], colleges: [], majors: [], classes: [] } }))
  await page.route('**/batches/*/records*', async route => {
    const spring = route.request().url().includes('/Spring/')
    if (spring) await pending
    await route.fulfill({ json: {
      batch: batches[spring ? 0 : 1], page: { items: [] },
      summary: {
        totalCount: spring ? 99 : 5, scoredCount: 4, passRate: 75,
        gradeDistribution: [{ grade: 'Good', count: 3 }, { grade: 'Fail', count: 1 }],
        statusDistribution: [{ status: 'Normal', count: 4 }, { status: 'Missing', count: 1 }],
      },
    } })
  })
  await page.route('**/batches/*/publish', route => {
    writes.push(new URL(route.request().url()).pathname)
    return route.fulfill({ status: 204 })
  })
  await page.goto('/physical-fitness')
  const first = page.waitForRequest('**/Spring/records*')
  await page.locator('.batch-name').getByText('Spring', { exact: true }).click()
  await first
  try {
    await page.getByRole('row').filter({ hasText: 'Fall' }).getByRole('button').press('Enter')
    await expect(page.locator('.grade-bars')).toContainText('75%')
  } finally {
    release()
  }
  await expect(page.locator('.summary-grid strong').last()).toHaveText('2')
  await page.getByRole('button', { name: '发布结果' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toContainText('5 条记录，其中 4 条已计分、1 条为特殊状态')
  await dialog.getByRole('button', { name: '取消' }).click()
  expect(writes).toEqual([])
  await page.getByRole('button', { name: '发布结果' }).click()
  await dialog.getByRole('button', { name: '确认发布' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual(['/api/physical-fitness/batches/Fall/publish'])
})

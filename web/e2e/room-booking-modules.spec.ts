import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

const options = {
  selectedTermId: 'spring', campuses: [], buildings: [],
  terms: [{ id: 'spring', name: '春季', startDate: '2026-01-01', endDate: '2099-12-31',
    isCurrent: true, hasPublishedTimetable: true }],
  timeSlots: [{ periodNumber: 1, name: '第一节', startTime: '08:00', endTime: '08:45' }],
}
const room = { id: 'lab', name: '实验一室', code: 'A01', capacity: 32, campusName: '北区', buildingName: '教学楼' }

test('student sees the free classroom for the selected term', async ({ page }) => {
  await moduleSession(page, 'Student')
  await page.route('**/api/timetables/free-classrooms/options*', route => route.fulfill({ json: options }))
  await page.route('**/api/timetables/free-classrooms?*', route => route.fulfill({ json: { items: [room] } }))
  await page.goto('/free-classrooms')
  await page.getByRole('button', { name: '查询空闲教室' }).click()
  await expect(page.locator('.room-item')).toContainText(room.name)
})

test('late availability cannot replace results for the new attendee count', async ({ page }) => {
  await moduleSession(page, 'Teacher', 'mingxu.campus-services')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/classroom-reservations/options*', route => route.fulfill({ json: {
    ...options, applicant: { id: 'viewer', collegeName: '学院' },
  } }))
  await page.route('**/api/classroom-reservations/mine*', route => route.fulfill({ json: { items: [], total: 0 } }))
  let release: () => void = () => {}
  const pending = new Promise<void>(resolve => { release = resolve })
  const endpoint = '**/api/classroom-reservations/availability?*'
  await page.route(endpoint, async route => {
    const first = new URL(route.request().url()).searchParams.get('attendeeCount') === '1'
    if (first) await pending
    await route.fulfill({ json: { items: first ? [] : [room] } })
  })
  await page.goto('/classroom-reservations')
  const search = page.getByRole('button', { name: '查询可用教室' })
  const first = page.waitForRequest(endpoint)
  await search.click()
  await first
  await page.getByRole('spinbutton').first().press('ArrowUp')
  await search.click()
  const summary = page.locator('.submit-row p')
  await expect(summary).toContainText('已找到 1 间')
  const late = page.waitForResponse(endpoint)
  release()
  await (await late).finished()
  await expect(summary).toContainText('已找到 1 间')
})

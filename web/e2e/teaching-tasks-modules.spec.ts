import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

const term = { id: 'spring', name: '春季', isCurrent: true }
const course = { id: 'lab', code: 'LAB', name: '实验课', collegeId: 'college', collegeName: '学院', nature: 'GeneralRequired' }

test.beforeEach(async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/base-data/terms', route => route.fulfill({ json: [term] }))
  await page.route('**/api/courses/options', route => route.fulfill({ json: [course] }))
})

test('teaching task pagination sends the current term and server cursor', async ({ page }) => {
  const queries: URLSearchParams[] = []
  await page.route('**/api/teaching-tasks?*', route => {
    const query = new URL(route.request().url()).searchParams
    queries.push(query)
    const first = !query.has('cursor')
    return route.fulfill({ json: { items: [], total: 21, hasMore: first, nextCursor: first ? 'after' : null } })
  })
  await page.goto('/teaching-tasks')
  await page.locator('.cursor-pager button').last().click()
  await expect.poll(() => queries.at(-1)?.get('cursor')).toBe('after')
  expect(queries.at(-1)?.get('academicTermId')).toBe(term.id)
  await page.locator('.cursor-pager button').first().click()
  await expect.poll(() => queries.length).toBe(3)
  expect(queries.at(-1)?.has('cursor')).toBe(false)
})

test('Moodle batch link requires preview and confirmation before saving', async ({ page }) => {
  const writes: unknown[] = []
  await page.route('**/api/teaching-tasks?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.route('**/api/teaching-tasks/moodle-course/batch-preview*', route =>
    route.fulfill({ json: { total: 3, eligible: 2, skipped: 1 } }))
  await page.route('**/api/teaching-tasks/moodle-course/batch', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { updated: 2 } })
  })
  await page.goto('/teaching-tasks')
  await page.getByRole('button', { name: '批量绑定 Moodle 链接' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('.el-select').last().click()
  await page.getByRole('option', { name: /实验课/ }).click()
  const url = 'https://example.org/course/view.php?id=1'
  await dialog.locator('.el-input input').fill(url)
  await dialog.getByRole('button', { name: '预览并确认' }).click()
  await expect(page.locator('.el-message-box')).toContainText('将绑定 2')
  expect(writes).toHaveLength(0)
  await page.locator('.el-message-box .el-button--primary').click()
  await expect.poll(() => writes).toEqual([{ academicTermId: term.id, courseId: course.id, url }])
})

test('switching public courses ignores a late teacher list from the previous course', async ({ page }) => {
  await page.route('**/api/teaching-tasks?*', route => route.fulfill({ json: { items: [], total: 0 } }))
  await page.route('**/api/courses/options', route => route.fulfill({ json: [
    course, { ...course, id: 'math', name: '数学课', code: 'MATH' },
  ] }))
  const root = '**/api/teacher-course-applications/eligible*'
  let release: () => void = () => {}
  const pending = new Promise<void>(resolve => { release = resolve })
  await page.route(root, async route => {
    const first = new URL(route.request().url()).searchParams.get('courseId') === course.id
    if (first) await pending
    await route.fulfill({ json: [{ name: first ? '实验教师' : '数学教师' }] })
  })
  await page.goto('/teaching-tasks')
  await page.getByRole('button', { name: '公共课合班生成' }).click()
  const dialog = page.getByRole('dialog')
  const picker = dialog.locator('.el-select').nth(1)
  const requested = page.waitForRequest(root)
  await picker.click()
  await page.getByRole('option', { name: /实验课/ }).click()
  await requested
  await picker.click()
  await page.getByRole('option', { name: /数学课/ }).click()
  await expect(dialog).toContainText('数学教师')
  const late = page.waitForResponse(root)
  release()
  await (await late).finished()
  await expect(dialog).not.toContainText('实验教师')
  await expect(dialog).toContainText('数学教师')
})

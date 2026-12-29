import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('inbox follows its cursor and marks the opened message as read', async ({ page }) => {
  await moduleSession(page, 'Student')
  const reads: string[] = []
  await page.route('**/api/notifications?**', route => {
    const next = new URL(route.request().url()).searchParams.get('cursor') === 'next'
    return route.fulfill({ json: {
      items: [{ id: next ? 'two' : 'one', title: next ? '第二条' : '第一条', content: '教学通知',
        category: 'General', isRead: false, createdAt: '2026-01-01T00:00:00Z' }],
      hasMore: !next, nextCursor: next ? null : 'next', unreadCount: 2,
    } })
  })
  await page.route('**/api/notifications/two/read', route => {
    reads.push(route.request().method())
    return route.fulfill({ json: {} })
  })
  await page.goto('/notifications')
  await expect(page.locator('.message-main h3')).toHaveText('第一条')
  await page.locator('.cursor-pager button').last().click()
  await page.getByText('第二条', { exact: true }).click()
  await expect.poll(() => reads).toEqual(['POST'])
  await expect(page.locator('.message-main .unread-label')).toHaveCount(0)
})

test('composer keeps a cross-page selection and draft until confirmed delivery', async ({ page }) => {
  await moduleSession(page, 'AcademicAdmin')
  const writes: unknown[] = []
  await page.route('**/api/notifications?**', route => route.fulfill({ json: { items: [], unreadCount: 0 } }))
  await page.route('**/api/notifications/composer', route => route.fulfill({ json: {
    audienceType: 'School', canFilterRecipients: true, audienceName: 'School', recipientCount: 10,
    maximumSelectedRecipients: 2, colleges: [], roles: [], teachingTasks: [], administrativeClasses: [],
  } }))
  await page.route('**/api/notifications/recipients?**', route => {
    const next = new URL(route.request().url()).searchParams.get('cursor') === 'next'
    return route.fulfill({ json: {
      items: [next ? { id: 'b', displayName: 'Blair' } : { id: 'a', displayName: 'Alex' }],
      hasMore: !next, nextCursor: next ? null : 'next', total: 10,
    } })
  })
  await page.route('**/api/notifications/send', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ json: { recipientCount: 2 } })
  })
  await page.route('**/api/notifications/sent?**', route => route.fulfill({ json: { items: [] } }))
  await page.goto('/notifications')
  const tabs = page.locator('.center-switcher')
  const compose = tabs.getByText('发消息')
  await compose.click()
  await page.getByText('指定收件人', { exact: true }).click()
  await page.locator('.recipient-row').filter({ hasText: 'Alex' }).click()
  await page.locator('.recipient-results .cursor-pager button').last().click()
  await page.locator('.recipient-row').filter({ hasText: 'Blair' }).click()
  const title = page.locator('.compose-form .el-input input')
  const editor = page.locator('.compose-form .ck-editor__editable')
  await title.fill('Lab reminder')
  await editor.fill('Bring a notebook')
  await editor.blur()
  await tabs.getByText('收件箱').click()
  await expect(editor).toBeHidden()
  await compose.click()
  await expect(title).toHaveValue('Lab reminder')
  await expect(editor).toContainText('Bring a notebook')
  const send = page.locator('.compose-actions button')
  const box = page.locator('.el-message-box')
  await send.click()
  await expect(box).toContainText('2 个账号')
  await box.getByText('继续编辑').click()
  expect(writes).toEqual([])
  await send.click()
  await box.getByRole('button', { name: '确认发送', exact: true }).click()
  await expect(page.locator('.sent-list')).toBeVisible()
  expect(writes).toEqual([expect.objectContaining({
    title: 'Lab reminder', recipientMode: 'Selected', recipientUserIds: ['a', 'b'], recipientFilter: null,
  })])
})

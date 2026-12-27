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

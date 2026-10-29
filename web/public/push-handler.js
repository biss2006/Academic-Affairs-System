self.addEventListener('push', event => {
  let payload = {}
  try {
    payload = event.data?.json() ?? {}
  } catch {
    payload = { body: event.data?.text() ?? '' }
  }
  const title = payload.title || '教务系统通知'
  event.waitUntil(self.registration.showNotification(title, {
    body: payload.body || '你有一条新的教务消息',
    icon: '/favicon.svg',
    badge: '/favicon.svg',
    tag: payload.notificationId || undefined,
    data: { url: payload.url || '/notifications' },
  }))
})

self.addEventListener('notificationclick', event => {
  event.notification.close()
  const requestedTarget = new URL(event.notification.data?.url || '/notifications', self.location.origin)
  const target = requestedTarget.origin === self.location.origin
    ? requestedTarget.href
    : new URL('/notifications', self.location.origin).href
  event.waitUntil((async () => {
    const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true })
    const existing = windows.find(client => new URL(client.url).origin === self.location.origin)
    if (existing) {
      await existing.focus()
      if ('navigate' in existing) await existing.navigate(target)
      return
    }
    await self.clients.openWindow(target)
  })())
})

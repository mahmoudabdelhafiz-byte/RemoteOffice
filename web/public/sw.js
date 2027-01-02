// Unifyri Office service worker: shows knocks and invitations as system notifications when the office isn't on
// screen, and opens the right thing when one is clicked. Served without caching (see deploy/nginx/default.conf).

self.addEventListener('install', () => self.skipWaiting())
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()))

async function officeWindows() {
  return self.clients.matchAll({ type: 'window', includeUncontrolled: true })
}

self.addEventListener('push', (event) => {
  let data = {}
  try {
    data = event.data ? event.data.json() : {}
  } catch {
    data = { title: 'Unifyri Office', body: event.data ? event.data.text() : '' }
  }
  event.waitUntil(
    (async () => {
      // The office is in front of them: it rings and shows the card itself.
      const windows = await officeWindows()
      if (windows.some((w) => w.focused && w.visibilityState === 'visible')) return
      await self.registration.showNotification(data.title || 'Unifyri Office', {
        body: data.body || '',
        tag: data.tag,
        renotify: true,
        requireInteraction: !!data.requireInteraction,
        icon: '/icon-192.png',
        badge: '/badge-96.png',
        data: { url: data.url || '/' },
        actions: (data.actions || []).slice(0, 2).map((a) => ({ action: a.action, title: a.title })),
      })
    })(),
  )
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const base = (event.notification.data && event.notification.data.url) || '/'
  const url = new URL(base, self.location.origin)
  if (event.action) url.searchParams.set('answer', event.action)
  const link = url.pathname + url.search
  const quiet = event.action === 'decline'

  event.waitUntil(
    (async () => {
      const windows = await officeWindows()
      const open = windows.find((w) => new URL(w.url).origin === self.location.origin)
      if (open) {
        // Hand the link to the open office, so a call already going isn't reloaded away.
        open.postMessage({ type: 'office-link', link })
        if (!quiet) await open.focus()
        return
      }
      await self.clients.openWindow(link)
    })(),
  )
})

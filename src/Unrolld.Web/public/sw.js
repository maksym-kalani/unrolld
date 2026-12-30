const cacheName = 'unrolld-offline-v2'
const offlineUrl = new URL('/offline.html', self.location.origin).href
const excluded = /^\/(api|swagger|openapi|assets|fonts|reference-art)(\/|$)/i

self.addEventListener('install', event => {
  event.waitUntil(caches.open(cacheName).then(cache => cache.add(new Request(offlineUrl, { cache: 'reload', credentials: 'omit', redirect: 'error' }))))
})

self.addEventListener('activate', event => {
  event.waitUntil((async () => {
    const keys = await caches.keys()
    await Promise.all(keys.filter(key => key.startsWith('unrolld-offline-') && key !== cacheName).map(key => caches.delete(key)))
    await self.clients.claim()
  })())
})

self.addEventListener('fetch', event => {
  const { request } = event
  if (request.method !== 'GET' || request.mode !== 'navigate') return
  const url = new URL(request.url)
  if (url.origin !== self.location.origin || excluded.test(url.pathname) || /\.[^/]+$/.test(url.pathname)) return
  event.respondWith(fetch(request).catch(async () => (await (await caches.open(cacheName)).match(offlineUrl)) ?? Response.error()))
})

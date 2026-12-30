import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { runInNewContext } from 'node:vm'
import { test } from 'node:test'

const offline = new Response('<h1>Немає мережі</h1>', { headers: { 'Content-Type': 'text/html' } })

test('the worker precaches only the public offline document and handles only app navigation', async () => {
  const listeners = new Map<string, (event: any) => void>()
  const assets: string[] = []
  runInNewContext(readFileSync(new URL('../public/sw.js', import.meta.url), 'utf8'), {
    self: { location: { origin: 'https://unrolld.test' }, addEventListener: (name: string, fn: (event: any) => void) => listeners.set(name, fn) },
    caches: { open: async () => ({ add: async (request: Request) => assets.push(new URL(request.url).pathname), match: async () => offline }) },
    Request, Response, URL, fetch: async () => { throw new Error('offline') },
  })
  let installed!: Promise<unknown>
  listeners.get('install')!({ waitUntil: (value: Promise<unknown>) => { installed = value } })
  await installed
  assert.deepEqual(assets, ['/offline.html'])
  let handled: Promise<Response> | undefined
  for (const [url, mode, method] of [
    ['https://unrolld.test/api/feed', 'navigate', 'GET'], ['https://unrolld.test/api/auth/login', 'cors', 'POST'],
    ['https://unrolld.test/api/files/1', 'cors', 'GET'], ['https://unrolld.test/assets/app.js', 'cors', 'GET'],
    ['https://other.test/campaigns', 'navigate', 'GET'],
  ]) {
    listeners.get('fetch')!({ request: { url, mode, method }, respondWith: (value: Promise<Response>) => { handled = value } })
    assert.equal(handled, undefined, url)
  }
  listeners.get('fetch')!({ request: { url: 'https://unrolld.test/campaigns/1/sessions', mode: 'navigate', method: 'GET' }, respondWith: (value: Promise<Response>) => { handled = value } })
  assert.equal(await handled, offline)
})

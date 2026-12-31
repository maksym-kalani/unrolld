import assert from 'node:assert/strict'
import { test } from 'node:test'
import { ApiError, createClient, wireId } from '../src/api/client.ts'

const json = (text: string, status = 200) => new Response(text, { status, headers: { 'Content-Type': 'application/json' } })
const credentials = (accessToken: string, refreshToken: string) => ({ accessToken, refreshToken, expiresAt: '2099-01-01T00:00:00Z' })
const session = (accessToken: string, refreshToken: string) => json(JSON.stringify(credentials(accessToken, refreshToken)))

test('preserves long identifiers in JSON bodies and responses', async () => {
  const received: RequestInit[] = []
  const client = createClient(async (url, init) => {
    assert.equal(url, '/api/bans')
    received.push(init)
    return json('{"id":9223372036854775807,"count":2}')
  })
  client.start(credentials('access', 'refresh'))
  const result = await client.request<{ id: bigint; count: number }>('/api/bans', { method: 'POST', body: { userId: wireId('9223372036854775807') } })
  assert.deepEqual(result, { id: 9223372036854775807n, count: 2 })
  assert.equal(received[0].body, '{"userId":9223372036854775807}')
  assert.throws(() => wireId('9223372036854775808'), RangeError)
  assert.throws(() => wireId('1e3'), RangeError)
})

test('uses the browser cache only for explicitly cacheable protected file reads', async () => {
  const received: RequestInit[] = []
  const policy = { 'Content-Type': 'image/png', 'Cache-Control': 'private, max-age=3600, must-revalidate', Vary: 'Authorization' }
  const client = createClient(async (_, init) => {
    received.push(init)
    return new Response('image', { headers: policy })
  })
  client.start(credentials('access', 'refresh'))
  await client.request('/api/files/1', { binary: true, cache: 'default' })
  await client.request('/api/files/1', { binary: true, cache: 'reload' })
  await client.request('/api/files/1', { binary: true })
  assert.deepEqual(received.map(init => init.cache), ['default', 'reload', 'no-store'])
  for (const init of received) {
    assert.equal(new Headers(init.headers).get('Authorization'), 'Bearer access')
    assert.equal(init.credentials, 'omit')
    assert.equal(init.redirect, 'error')
  }
})

test('cache options cannot make JSON, authentication, writes or unrelated binary routes cacheable', async () => {
  const client = createClient(async (_, init) => {
    assert.equal(init.cache, 'no-store')
    return json('{}')
  })
  client.start(credentials('access', 'refresh'))
  await client.request('/api/users/1', { cache: 'default' })
  await client.request('/api/files/1', { cache: 'default' })
  await client.request('/api/files/1', { method: 'POST', binary: true, cache: 'reload' })
  await client.request('/api/other', { binary: true, cache: 'default' })
  await client.request('/api/auth/session', { method: 'POST', anonymous: true, cache: 'default' })
})

test('failed cacheable file reads still reject and use the next identity credentials', async () => {
  const authorizations: (string | null)[] = []
  const client = createClient(async (_, init) => {
    authorizations.push(new Headers(init.headers).get('Authorization'))
    return new Response('{}', { status: 404, headers: { 'Content-Type': 'application/problem+json', 'Cache-Control': 'no-store' } })
  })
  client.start(credentials('first', 'refresh'))
  await assert.rejects(client.request('/api/files/1', { binary: true, cache: 'default' }), { status: 404 })
  client.start(null)
  await assert.rejects(client.request('/api/files/1', { binary: true, cache: 'default' }), { status: 401 })
  client.start(credentials('second', 'refresh'))
  await assert.rejects(client.request('/api/files/1', { binary: true, cache: 'default' }), { status: 404 })
  assert.deepEqual(authorizations, ['Bearer first', 'Bearer second'])
})

test('refreshes only once for overlapping unauthorized reads', async () => {
  let refreshes = 0
  const client = createClient(async (url, init) => {
    if (url === '/api/auth/refresh') {
      refreshes++
      assert.equal(init.body, '{"refreshToken":"old-refresh"}')
      await new Promise(resolve => setTimeout(resolve, 10))
      return session('new-access', 'new-refresh')
    }
    return new Headers(init.headers).get('Authorization') === 'Bearer new-access' ? json('{"id":1}') : new Response('{}', { status: 401, headers: { 'WWW-Authenticate': 'Bearer', 'Content-Type': 'application/json' } })
  })
  client.start(credentials('old-access', 'old-refresh'))
  assert.deepEqual(await Promise.all([client.request('/api/users/me'), client.request('/api/users/me')]), [{ id: 1 }, { id: 1 }])
  assert.equal(refreshes, 1)
})

test('a bare 401 on a protected read gets one refresh and then requires sign-in', async () => {
  const calls: string[] = []
  const expired: boolean[] = []
  const client = createClient(async url => {
    calls.push(url)
    return url === '/api/auth/refresh' ? session('new-access', 'new-refresh') : json('{}', 401)
  })
  client.subscribe((credentials, lost) => { if (!credentials) expired.push(lost) })
  client.start(credentials('access', 'refresh'))
  await assert.rejects(client.request('/api/games'), { status: 401 })
  assert.deepEqual(calls, ['/api/games', '/api/auth/refresh', '/api/games'])
  assert.deepEqual(expired, [true])
  assert.equal(client.active(), false)
})

test('does not replay a write after a transport failure', async () => {
  let attempts = 0
  const client = createClient(async () => { attempts++; throw new TypeError('Offline') })
  client.start(credentials('access', 'refresh'))
  await assert.rejects(client.request('/api/bans', { method: 'POST', body: {} }), error => error instanceof ApiError && error.unknownOutcome)
  assert.equal(attempts, 1)
})

test('account-wide logout is authorized and bodyless and invalidates old reads', async () => {
  let finish!: (value: Response) => void
  const client = createClient(async (url, init) => {
    assert.equal(new Headers(init.headers).get('Authorization'), 'Bearer access')
    if (url === '/api/auth/revoke') {
      assert.equal(init.method, 'POST')
      assert.equal(init.body, undefined)
      return new Response(null, { status: 204 })
    }
    return new Promise(resolve => { finish = resolve })
  })
  client.start(credentials('access', 'refresh'))
  const read = client.request('/api/users/me')
  await client.logout()
  finish(json('{"id":1}'))
  await assert.rejects(read, { name: 'AbortError' })
  assert.equal(client.active(), false)
})

test('rejects paths outside the same-origin API before making a request', async () => {
  const client = createClient(async () => { assert.fail('must not send an HTTP request') })
  for (const path of ['https://other.example/api/me', '//other.example/api/me', '/api/../login', '/api/%2e%2e/login', '/api/a\\b']) {
    await assert.rejects(client.request(path, { anonymous: true }), RangeError)
  }
})

test('sends browser cookies only for browser session commands', async () => {
  const client = createClient(async (url, init) => {
    const headers = new Headers(init.headers)
    if (url === '/api/auth/session') {
      assert.equal(init.credentials, 'same-origin')
      assert.equal(headers.get('X-Unrolld-Web'), '1')
      assert.equal(headers.get('Authorization'), null)
      return session('access', 'refresh')
    }
    assert.equal(url, '/api/notifications/unseen-count')
    assert.equal(init.credentials, 'omit')
    assert.equal(headers.get('X-Unrolld-Web'), null)
    assert.equal(headers.get('Authorization'), 'Bearer access')
    return json('{"count":2}')
  })
  client.start(await client.request('/api/auth/session', { method: 'POST', anonymous: true }))
  assert.deepEqual(await client.request('/api/notifications/unseen-count'), { count: 2 })
})

test('retains business authentication errors without rotating credentials', async () => {
  const calls: string[] = []
  const client = createClient(async url => {
    calls.push(url)
    return new Response('{"detail":"Incorrect current password"}', { status: 401, headers: { 'WWW-Authenticate': 'Bearer', 'Content-Type': 'application/problem+json' } })
  })
  client.start(credentials('access', 'refresh'))
  await assert.rejects(client.request('/api/auth/change-password', { method: 'POST' }), { message: 'Incorrect current password' })
  assert.deepEqual(calls, ['/api/auth/change-password'])
  assert.equal(client.active(), true)
})

test('sign-out immediately clears local access while the server reply is pending', async () => {
  let finish!: (value: Response) => void
  const client = createClient(async (url, init) => {
    assert.equal(url, '/api/auth/revoke')
    assert.equal(new Headers(init.headers).get('Authorization'), 'Bearer access')
    return new Promise(resolve => { finish = resolve })
  })
  client.start(credentials('access', 'refresh'))
  const result = client.logout()
  const active = client.active()
  finish(new Response(null, { status: 204 }))
  await result
  assert.equal(active, false)
})

test('a new login cannot overtake a pending account-wide revoke', async () => {
  let finish!: (value: Response) => void
  const calls: string[] = []
  const client = createClient(async url => {
    calls.push(url)
    if (url === '/api/auth/revoke') return new Promise(resolve => { finish = resolve })
    return session('new-access', 'new-refresh')
  })
  client.start(credentials('access', 'refresh'))
  const logout = client.logout()
  const first = await client.request('/api/auth/login', { anonymous: true, method: 'POST' }).catch(error => error)
  finish(new Response(null, { status: 204 }))
  await logout
  assert.equal(first.status, 409)
  assert.deepEqual(calls, ['/api/auth/revoke'])
  await client.request('/api/auth/login', { anonymous: true, method: 'POST' })
  assert.deepEqual(calls, ['/api/auth/revoke', '/api/auth/login'])
})

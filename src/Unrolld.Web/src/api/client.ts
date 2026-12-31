import { t } from '../i18n/index.ts'
import { parse, stringify } from 'lossless-json'

export type Id = number | bigint
export type Credentials = { accessToken: string; refreshToken: string; expiresAt: string }
export type RequestOptions = { method?: 'GET' | 'POST' | 'PUT' | 'DELETE'; body?: unknown; anonymous?: boolean; signal?: AbortSignal; binary?: boolean; cache?: 'default' | 'reload' }
export type Problem = { title?: string; detail?: string; traceId?: string; errors?: Record<string, string[]> }

export class ApiError extends Error {
  readonly status: number
  readonly unknownOutcome: boolean
  readonly problem: Problem

  constructor(status: number, problem: Problem = {}, unknownOutcome = false) {
    super(problem.detail || problem.title || (status ? t('requestFailed', { p1: status }) : t('couldNotConnectToUnrolld')))
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
    this.unknownOutcome = unknownOutcome
  }
}

export const wireId = (value: string | Id): bigint => {
  if (typeof value === 'number' && !Number.isSafeInteger(value)) throw new RangeError(t('invalidIdentifier'))
  const text = String(value)
  if (!/^[1-9]\d{0,18}$/.test(text) || BigInt(text) > 9223372036854775807n) throw new RangeError(t('invalidIdentifier'))
  return BigInt(text)
}

export type Query = Record<string, string | Id | boolean | readonly string[] | null | undefined>
export function apiPath(path: string, query: Query = {}) {
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query)) {
    if (value == null || value === '') continue
    if (Array.isArray(value)) value.forEach(item => params.append(key, item))
    else params.append(key, String(value))
  }
  return params.size ? `${path}?${params}` : path
}

const browserSessionPaths = new Set(['/api/auth/login', '/api/auth/register', '/api/auth/session', '/api/auth/revoke'])
const identityChanged = () => new DOMException('Identity changed', 'AbortError')
const validApiPath = (path: string) => path.startsWith('/api/') && !/[\\#\u0000-\u0020]/.test(path) && new URL(path, 'https://unrolld.invalid').pathname.startsWith('/api/')
const parseNumber = (text: string) => {
  const value = Number(text)
  return /^-?\d+$/.test(text) && !Number.isSafeInteger(value) ? BigInt(text) : value
}

export function createClient(send: (url: string, init: RequestInit) => Promise<Response> = (url, init) => fetch(url, init)) {
  let current: Credentials | null = null
  let generation = 0
  let renewal: Promise<void> | null = null
  let rotating: Promise<Credentials> | null = null
  let termination: Promise<void> | null = null
  type Listener = (credentials: Credentials | null, expired: boolean) => void
  const listeners = new Set<Listener>()
  const publish = (expired = false) => listeners.forEach(listener => listener(current, expired))
  const start = (credentials: Credentials | null, expired = false) => {
    generation++
    renewal = null
    rotating = null
    current = credentials
    publish(expired)
  }
  const check = (epoch: number) => { if (epoch !== generation) throw identityChanged() }

  async function exchange<T>(url: string, options: RequestOptions, bearer?: string): Promise<T> {
    const method = options.method ?? 'GET'
    const headers = new Headers({ Accept: options.binary ? '*/*' : 'application/json, application/problem+json' })
    const browserSession = method === 'POST' && browserSessionPaths.has(url)
    if (browserSession) headers.set('X-Unrolld-Web', '1')
    if (bearer) headers.set('Authorization', `Bearer ${bearer}`)
    let body: BodyInit | undefined
    if (options.body instanceof FormData) body = options.body
    else if (options.body !== undefined) {
      headers.set('Content-Type', 'application/json')
      body = stringify(options.body)
    }
    let response: Response
    const timeout = AbortSignal.timeout(30000)
    try {
      response = await send(url, {
        method, headers, body, signal: options.signal ? AbortSignal.any([options.signal, timeout]) : timeout,
        credentials: browserSession ? 'same-origin' : 'omit',
        cache: bearer && method === 'GET' && options.binary && /^\/api\/files\/[1-9]\d*$/.test(url) ? options.cache ?? 'no-store' : 'no-store',
        redirect: 'error',
      })
    } catch (error) {
      if (options.signal?.aborted) throw error
      throw new ApiError(0, {}, method !== 'GET')
    }
    if (!response.ok) {
      let problem: Problem = {}
      if (response.headers.get('Content-Type')?.includes('json')) {
        try {
          const value: unknown = await response.json()
          if (value && typeof value === 'object') problem = value
        } catch { problem = {} }
      }
      throw new ApiError(response.status, problem, method !== 'GET' && response.status >= 500)
    }
    if (response.status === 204) return undefined as T
    try {
      if (options.binary) return await response.blob() as T
      const text = await response.text()
      if (text && !response.headers.get('Content-Type')?.includes('json')) throw new Error('Unexpected response type')
      return (text ? parse(text, null, parseNumber) : undefined) as T
    } catch (error) {
      if (options.signal?.aborted) throw error
      throw new ApiError(0, { title: t('theServerResponseIsUnavailable') }, method !== 'GET')
    }
  }

  async function refresh(epoch: number, stale: Credentials) {
    check(epoch)
    if (!current) throw new ApiError(401)
    if (current !== stale) return
    if (!renewal) {
      const attempt = exchange<Credentials>('/api/auth/refresh', { method: 'POST', body: { refreshToken: stale.refreshToken } })
      rotating = attempt
      const operation = attempt
        .then(next => { check(epoch); current = next; publish() })
        .catch(error => { if (epoch === generation) start(null, true); throw error })
        .finally(() => { if (renewal === operation) { renewal = null; rotating = null } })
      renewal = operation
    }
    await renewal
  }

  async function request<T = void>(url: string, options: RequestOptions = {}): Promise<T> {
    if (!validApiPath(url)) throw new RangeError(t('invalidApiAddress'))
    const epoch = generation
    if (options.anonymous) {
      if (termination && options.method === 'POST') throw new ApiError(409, { detail: t('waitForSignOutToFinish') })
      return exchange<T>(url, options)
    }
    const previous = current
    if (!previous) throw new ApiError(401)
    if (Date.parse(previous.expiresAt) <= Date.now()) await refresh(epoch, previous)
    check(epoch)
    const used = current!
    try {
      const result = await exchange<T>(url, options, used.accessToken)
      check(epoch)
      return result
    } catch (error) {
      check(epoch)
      if (!(error instanceof ApiError) || error.status !== 401 || options.signal?.aborted) throw error
      if ((options.method ?? 'GET') !== 'GET') throw error
      await refresh(epoch, used)
      check(epoch)
      try {
        const result = await exchange<T>(url, options, current!.accessToken)
        check(epoch)
        return result
      } catch (retryError) {
        check(epoch)
        if (retryError instanceof ApiError && retryError.status === 401 && !options.signal?.aborted) start(null, true)
        throw retryError
      }
    }
  }

  async function logout() {
    if (termination) return termination
    const old = current
    const inflight = rotating
    if (!old) return
    start(null)
    const operation = (async () => {
      const credential = inflight ? await inflight : Date.parse(old.expiresAt) <= Date.now()
        ? await exchange<Credentials>('/api/auth/refresh', { method: 'POST', body: { refreshToken: old.refreshToken } }) : old
      await exchange('/api/auth/revoke', { method: 'POST' }, credential.accessToken)
    })()
    termination = operation
    try { await operation }
    finally { if (termination === operation) termination = null }
  }

  function subscribe(listener: Listener) {
    listeners.add(listener)
    return () => listeners.delete(listener)
  }

  return { request, start, logout, active: () => current !== null, subscribe }
}

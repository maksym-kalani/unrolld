import { t } from './i18n/index.ts'
import { shallowRef } from 'vue'
import { ApiError, createClient, wireId } from './api/client.ts'
import type { Credentials } from './api/client.ts'

export type Viewer = { id: string; userName: string; roles: string[] }
export const client = createClient()
export const viewer = shallowRef<Viewer | null>(null)
export const identity = shallowRef(0)
export const sessionExpired = shallowRef(false)
export const profilePictureVersion = shallowRef(0)
export const notice = shallowRef('')
export const signoutPending = shallowRef(false)
const browserSessionMarker = 'unrolld-browser-session=1'
let intendedRoute: string | undefined

const hasBrowserSession = () => document.cookie.split(';').some(cookie => cookie.trim() === browserSessionMarker)
function setBrowserSession(active: boolean) {
  document.cookie = `${browserSessionMarker}; Path=/; SameSite=Strict${location.protocol === 'https:' ? '; Secure' : ''}${active ? '' : '; Max-Age=0'}`
}

export function claims(accessToken: string): Viewer {
  const part = accessToken.split('.')[1]
  if (!part) throw new Error(t('invalidSignInResponse'))
  const bytes = Uint8Array.from(atob(part.replace(/-/g, '+').replace(/_/g, '/')), char => char.charCodeAt(0))
  const body = JSON.parse(new TextDecoder().decode(bytes))
  if (typeof body.sub !== 'string') throw new Error(t('theUserIdIsMissing'))
  const roles = body['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ?? body.role ?? []
  return { id: String(wireId(body.sub)), userName: typeof body.username === 'string' ? body.username : '', roles: Array.isArray(roles) ? roles.filter(role => typeof role === 'string') : [roles].filter(role => typeof role === 'string') }
}

client.subscribe((credentials, expired) => {
  sessionExpired.value = expired
  if (expired) setBrowserSession(false)
  const next = credentials ? claims(credentials.accessToken) : null
  if (next?.id !== viewer.value?.id) {
    notice.value = ''
    identity.value++
  }
  viewer.value = next
})

export const staff = () => viewer.value?.roles.some(role => role === 'Admin' || role === 'Moderator') ?? false
export const admin = () => viewer.value?.roles.includes('Admin') ?? false
export const landing = () => '/feed'

export function keepReturn(path: string) { intendedRoute = path }
export function takeReturn(allowed: (path: string) => boolean) {
  const target = intendedRoute
  intendedRoute = undefined
  return target && allowed(target) ? target : landing()
}

export async function restoreSession() {
  if (!hasBrowserSession()) return
  try {
    const credentials = await client.request<Credentials>('/api/auth/session', {
      method: 'POST', anonymous: true, signal: AbortSignal.timeout(5000),
    })
    if (!hasBrowserSession()) return
    claims(credentials.accessToken)
    client.start(credentials)
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) client.start(null, true)
  }
}

export async function authenticate(form: 'login' | 'register', values: Record<string, string>, signal: AbortSignal) {
  const credentials = await client.request<Credentials>(`/api/auth/${form}`, { method: 'POST', anonymous: true, body: values, signal })
  if (signal.aborted) throw new DOMException('Navigation changed', 'AbortError')
  claims(credentials.accessToken)
  setBrowserSession(true)
  client.start(credentials)
}

export function requireSignIn() {
  setBrowserSession(false)
  client.start(null)
}

export async function signOut() {
  if (signoutPending.value) return
  setBrowserSession(false)
  signoutPending.value = true
  try { await client.logout(); notice.value = t('signedOutOnAllDevices') }
  catch { notice.value = t('signedOutOnThisDeviceThe') }
  finally { signoutPending.value = false }
}

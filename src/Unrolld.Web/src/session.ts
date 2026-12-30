import { shallowRef } from 'vue'
import { createClient, wireId } from './api/client.ts'
import type { Credentials } from './api/client.ts'

export type Viewer = { id: string; userName: string; roles: string[] }
export const client = createClient()
export const viewer = shallowRef<Viewer | null>(null)
export const identity = shallowRef(0)
export const notice = shallowRef('')
export const signoutPending = shallowRef(false)
let intendedRoute: string | undefined

export function claims(accessToken: string): Viewer {
  const part = accessToken.split('.')[1]
  if (!part) throw new Error('Некоректна відповідь входу.')
  const bytes = Uint8Array.from(atob(part.replace(/-/g, '+').replace(/_/g, '/')), char => char.charCodeAt(0))
  const body = JSON.parse(new TextDecoder().decode(bytes))
  if (typeof body.sub !== 'string') throw new Error('Відсутній ідентифікатор користувача.')
  const roles = body['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ?? body.role ?? []
  return { id: String(wireId(body.sub)), userName: typeof body.username === 'string' ? body.username : '', roles: Array.isArray(roles) ? roles.filter(role => typeof role === 'string') : [roles].filter(role => typeof role === 'string') }
}

client.subscribe(credentials => {
  const next = credentials ? claims(credentials.accessToken) : null
  if (next?.id !== viewer.value?.id) identity.value++
  viewer.value = next
})

export const staff = () => viewer.value?.roles.some(role => role === 'Admin' || role === 'Moderator') ?? false
export const admin = () => viewer.value?.roles.includes('Admin') ?? false
export const landing = () => staff() ? '/staff/users' : '/campaigns'

export function keepReturn(path: string) { intendedRoute = path }
export function takeReturn(allowed: (path: string) => boolean) {
  const target = intendedRoute
  intendedRoute = undefined
  return target && allowed(target) ? target : landing()
}

export async function authenticate(form: 'login' | 'register', values: Record<string, string>, signal: AbortSignal) {
  const credentials = await client.request<Credentials>(`/api/auth/${form}`, { method: 'POST', anonymous: true, body: values, signal })
  if (signal.aborted) throw new DOMException('Navigation changed', 'AbortError')
  claims(credentials.accessToken)
  client.start(credentials)
}

export async function signOut() {
  if (signoutPending.value) return
  signoutPending.value = true
  try { await client.logout(); notice.value = 'Сеанси завершено на всіх пристроях.' }
  catch { notice.value = 'Вихід на цьому пристрої виконано. Сервер не підтвердив завершення всіх сеансів.' }
  finally { signoutPending.value = false }
}

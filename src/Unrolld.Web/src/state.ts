import { onScopeDispose, ref, shallowRef, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ApiError, apiPath, wireId } from './api/client.ts'
import type { Id, Query } from './api/client.ts'

export type Page<T> = { items: T[]; page: number; totalPages: number; pageSize: number; totalCount: number }
export const same = (left: unknown, right: unknown) => left != null && right != null && String(left) === String(right)
export const asId = (value: unknown) => String(wireId(String(value)))
export const dateOnly = (text?: string | null) => text ? new Intl.DateTimeFormat('uk-UA', { dateStyle: 'long', timeZone: 'UTC' }).format(new Date(`${text}T12:00:00Z`)) : 'Дата не визначена'
export const dateTime = (text?: string | null) => text ? new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'UTC' }).format(new Date(text)) + ' UTC' : ''
export const labels: Record<string, string> = { Ongoing: 'Триває', Paused: 'На паузі', Ended: 'Завершено', Held: 'Враховано', Planned: 'Заплановано', Cancelled: 'Скасовано', Admin: 'Адміністратор', Moderator: 'Модератор', User: 'Користувач', Monday: 'Понеділок', Tuesday: 'Вівторок', Wednesday: 'Середа', Thursday: 'Четвер', Friday: 'П’ятниця', Saturday: 'Субота', Sunday: 'Неділя' }
export const label = (text: string) => labels[text] ?? text
export const weekdays = Object.keys(labels).slice(-7)
export const fileBody = (file: File) => { const data = new FormData(); data.set('file', file); return data }
export const errorText = (error: unknown) => error instanceof ApiError ? error.message : error instanceof RangeError ? error.message : 'Сталася помилка. Спробуйте ще раз.'
export const safeExternal = (text: string) => {
  try { const url = new URL(text); return ['http:', 'https:'].includes(url.protocol) ? url.href : undefined } catch { return undefined }
}

export function useLoad<T>(read: (signal: AbortSignal) => Promise<T>, key: () => string) {
  const value = shallowRef<T | null>(null)
  const loading = ref(false)
  const error = shallowRef<unknown>(null)
  let controller: AbortController | undefined
  async function reload(preserve = false) {
    controller?.abort()
    const request = new AbortController()
    controller = request
    if (!preserve) value.value = null
    loading.value = true
    error.value = null
    try {
      const next = await read(request.signal)
      if (request.signal.aborted) return false
      value.value = next
      return true
    } catch (failure) {
      if (!request.signal.aborted) error.value = failure
      return false
    } finally { if (!request.signal.aborted) loading.value = false }
  }
  watch(key, () => { void reload() }, { immediate: true })
  onScopeDispose(() => controller?.abort())
  return { value, loading, error, reload }
}

export function useQuery() {
  const route = useRoute()
  const router = useRouter()
  const read = (key: string) => typeof route.query[key] === 'string' ? route.query[key] as string : ''
  const page = () => Math.min(10000000, Math.max(1, Number.parseInt(read('page'), 10) || 1))
  const filters = (keys: string[]) => Object.fromEntries(keys.map(key => [key, read(key)]))
  const list = (path: string, query: Query = {}) => apiPath(path, { page: page(), ...query })
  const set = (query: Record<string, string | number | undefined>) => router.push({ path: route.path, query })
  const toPage = (next: number) => router.push({ path: route.path, query: { ...route.query, page: next === 1 ? undefined : next } })
  return { route, router, read, page, filters, list, set, toPage }
}

export const encodeId = (id: Id | string) => String(wireId(id))

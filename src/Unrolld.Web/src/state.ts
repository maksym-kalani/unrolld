import { computed, onScopeDispose, ref, shallowRef, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ApiError, apiPath, wireId } from './api/client.ts'
import type { Id, Query, RequestOptions } from './api/client.ts'
import { client, identity, notice } from './session.ts'
import { d, t } from './i18n/index.ts'

export type Page<T> = { items: T[]; page: number; totalPages: number; pageSize: number; totalCount: number }
export const same = (left: unknown, right: unknown) => left != null && right != null && String(left) === String(right)
export const asId = (value: unknown) => String(wireId(String(value)))
export const dateOnly = (text?: string | null) => text ? d(new Date(`${text}T12:00:00Z`), 'calendar') : t('dateNotSet')
export const instanceTime = (local: string) => `${local.slice(11, 16)} ${local.slice(8, 10)}.${local.slice(5, 7)}.${local.slice(0, 4)}`
export const dateTime = (text?: string | null) => text ? d(new Date(text), 'timestamp') + ' UTC' : ''
const labels = computed<Record<string, string>>(() => ({ Ongoing: t('ongoing'), Paused: t('paused'), Ended: t('ended'), Held: t('recorded'), Planned: t('scheduled'), Cancelled: t('cancelled'), Admin: t('administrator'), Moderator: t('moderator'), User: t('user'), Monday: t('monday'), Tuesday: t('tuesday'), Wednesday: t('wednesday'), Thursday: t('thursday'), Friday: t('friday'), Saturday: t('saturday'), Sunday: t('sunday') }))
export const label = (text: string) => labels.value[text] ?? text
export const weekdays = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']
export const fileBody = (file: File) => { const data = new FormData(); data.set('file', file); return data }
export const errorText = (error: unknown) => error instanceof ApiError ? error.message : error instanceof RangeError ? error.message : t('somethingWentWrongTryAgain')
export const safeExternal = (text: string) => {
  try { const url = new URL(text); return ['http:', 'https:'].includes(url.protocol) ? url.href : undefined } catch { return undefined }
}

export function useDirectAction(refresh: () => Promise<unknown>) {
  const busy = ref(false)
  const route = useRoute()
  async function run(path: string, method: NonNullable<RequestOptions['method']>, body?: unknown) {
    if (busy.value) return
    const epoch = identity.value
    const source = route.fullPath
    busy.value = true
    try {
      await client.request(path, { method, body })
    } catch (failure) {
      if (epoch === identity.value) notice.value = errorText(failure)
    } finally {
      try { if (epoch === identity.value && route.fullPath === source) await refresh() }
      finally { busy.value = false }
    }
  }
  return { run, busy }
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
  const page = (key = 'page') => Math.min(10000000, Math.max(1, Number.parseInt(read(key), 10) || 1))
  const filters = (keys: string[]) => Object.fromEntries(keys.map(key => [key, read(key)]))
  const list = (path: string, query: Query = {}) => apiPath(path, { page: page(), ...query })
  const set = (query: Record<string, string | number | undefined>) => router.push({ path: route.path, query })
  const toPage = (next: number) => router.push({ path: route.path, query: { ...route.query, page: next === 1 ? undefined : next } })
  return { route, router, read, page, filters, list, set, toPage }
}

export const encodeId = (id: Id | string) => String(wireId(id))

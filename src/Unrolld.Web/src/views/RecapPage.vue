<script setup lang="ts">
import { computed, onMounted, onScopeDispose, ref, watch } from 'vue'
import { apiPath } from '../api/client.ts'
import type { Recap } from '../api/model.ts'
import LoadState from '../components/LoadState.vue'
import RecapArtwork from '../components/RecapArtwork.vue'
import { t } from '../i18n/index.ts'
import { downloadRecap } from '../recapImage.ts'
import { recapCards, recapYear } from '../recaps.ts'
import { client, viewer } from '../session.ts'
import { encodeId, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const labels = [
  'recapSessions', 'recapGames', 'recapTopGames', 'recapCampaigns', 'recapTopCampaigns', 'recapTopTags', 'recapPlayer',
  'recapMaster', 'recapTopMasters', 'recapCoPlayers', 'recapTopCoPlayers', 'recapMonthly', 'recapPeak', 'recapActive',
  'recapAverage', 'recapStreak', 'recapFavorites', 'recapWishlist', 'recapReviews',
] as const
const query = useQuery()
const year = computed(() => recapYear(query.route.params.year))
const fromInbox = computed(() => query.read('source') === 'notifications')
const back = computed(() => fromInbox.value || !viewer.value ? { path: '/notifications' } : {
  path: `/users/${encodeId(viewer.value.id)}/statistics`, query: { recapPage: query.read('recapPage') || undefined },
})
const { value, loading, error, reload } = useLoad(async signal => {
  const issue = year.value
  if (!issue) return null
  const page = await client.request<Page<Recap>>(apiPath('/api/recaps', { year: issue }), { signal })
  return page.items.find(item => item.year === issue) ?? null
}, () => String(year.value))
const cards = computed(() => value.value ? recapCards(value.value) : [])
const index = ref(0)
const card = computed(() => cards.value[index.value])
const title = computed(() => card.value ? t(labels[card.value.art - 1]!) : '')
const artwork = ref<HTMLElement>()
const saving = ref(false)
const saveError = ref(false)
let save: AbortController | undefined
let touch: Touch | undefined
watch(year, () => { index.value = 0; save?.abort() })
watch(index, () => { saveError.value = false })
function step(amount: number) {
  index.value = Math.max(0, Math.min(cards.value.length - 1, index.value + amount))
}
function keys(event: KeyboardEvent) {
  if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) return
  if (event.key === 'Escape') {
    void query.router.push(back.value)
    return
  }
  if (!card.value || event.target instanceof HTMLSelectElement) return
  if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return
  event.preventDefault()
  step(event.key === 'ArrowRight' ? 1 : -1)
}
function swipe(event: TouchEvent) {
  const end = Array.from(event.changedTouches).find(item => item.identifier === touch?.identifier)
  if (touch && end) {
    const x = end.clientX - touch.clientX
    if (Math.abs(x) > 45 && Math.abs(x) > Math.abs(end.clientY - touch.clientY) * 1.3) step(x < 0 ? 1 : -1)
  }
  touch = undefined
}
async function download() {
  const svg = artwork.value?.querySelector('svg')
  if (!svg || saving.value || !value.value) return
  saving.value = true
  saveError.value = false
  save = new AbortController()
  const signal = save.signal
  try { await downloadRecap(svg, `unrolld-recap-${value.value.year}-${index.value + 1}.png`, signal) }
  catch { if (!signal.aborted) saveError.value = true }
  finally { saving.value = false }
}
onMounted(() => window.addEventListener('keydown', keys))
onScopeDispose(() => { save?.abort(); window.removeEventListener('keydown', keys) })
</script>

<template>
  <section class="recap-view" aria-labelledby="recap-title">
    <header class="recap-toolbar">
      <RouterLink :to="back" class="recap-back" :aria-label="t('goBack')">
        <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m11 5-7 7 7 7M4 12h16" /></svg>
      </RouterLink>
      <h1 id="recap-title">{{ year ? t('recapIssue', { year }) : t('recaps') }}</h1>
      <span v-if="card" class="recap-counter">{{ index + 1 }} / {{ cards.length }}</span>
    </header>
    <LoadState :loading="loading" :error="error" @retry="reload()">
      <template v-if="value && card">
        <div class="recap-meter" aria-hidden="true"><span :style="{ width: `${100 * (index + 1) / cards.length}%` }" /></div>
        <div ref="artwork" class="recap-frame" aria-live="polite" @touchstart.passive="touch = $event.touches.length === 1 ? $event.touches[0] : undefined" @touchcancel="touch = undefined" @touchend.passive="swipe">
          <RecapArtwork :card="card" :title="title" :year="value.year" />
        </div>
        <div class="recap-controls">
          <button type="button" :disabled="index === 0" :aria-label="t('previous')" @click="step(-1)"><span aria-hidden="true">‹</span></button>
          <button type="button" class="recap-download" :disabled="saving" @click="download">{{ t('recapDownload') }}</button>
          <button type="button" :disabled="index === cards.length - 1" :aria-label="t('next')" @click="step(1)"><span aria-hidden="true">›</span></button>
        </div>
        <p v-if="saveError" class="message" role="alert">{{ t('recapDownloadFailed') }}</p>
      </template>
      <p v-else class="empty">{{ t('recapUnavailable') }}</p>
    </LoadState>
  </section>
</template>

<style scoped>
.recap-view {width:min(100%,32rem,max(15rem,calc((100svh - 11.5rem) * .6)));margin-inline:auto}
.recap-toolbar,.recap-controls {display:grid;grid-template-columns:1fr auto 1fr;align-items:center;gap:.35rem}
.recap-toolbar {margin-bottom:.45rem}
.recap-toolbar h1 {font:700 .95rem/1.15 Reading,sans-serif;margin:0;text-align:center}
.recap-back {justify-self:start;display:grid;place-items:center;min-height:2.75rem;min-width:2.75rem}
.recap-counter {justify-self:end;font-size:.85rem;font-variant-numeric:tabular-nums;white-space:nowrap}
.recap-meter {height:3px;margin-bottom:.45rem;background:var(--soft-line)}
.recap-meter span {height:100%;display:block;background:var(--accent)}
.recap-frame {aspect-ratio:3/5;touch-action:pan-y pinch-zoom;overflow:hidden;border-radius:.6rem;background:#111A33;box-shadow:0 2px 7px #332d2726}
.recap-frame :deep(svg) {width:100%;height:100%;display:block}
.recap-controls {margin-top:.5rem}
.recap-controls button {min-height:2.75rem;min-width:2.75rem}
.recap-controls button:first-child {justify-self:start}
.recap-controls button:last-child {justify-self:end}
.recap-download {border-radius:2rem;border-color:var(--soft-line)}
@media (max-width:420px) {.recap-view {width:min(100%,calc((max(620px,100svh) - 9.75rem) * .6))}}
</style>

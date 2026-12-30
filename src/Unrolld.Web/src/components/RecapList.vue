<script setup lang="ts">
import { apiPath } from '../api/client.ts'
import type { Recap } from '../api/model.ts'
import { locale, t } from '../i18n/index.ts'
import { recapPeriod, recapUrl } from '../recaps.ts'
import { client } from '../session.ts'
import { useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'
import LoadState from './LoadState.vue'
import Pager from './Pager.vue'

const query = useQuery()
const page = () => query.page('recapPage')
const { value, loading, error, reload } = useLoad(
  signal => client.request<Page<Recap>>(apiPath('/api/recaps', { page: page() }), { signal }),
  () => String(page()),
)
function changePage(next: number) {
  return query.set({ from: query.read('from') || undefined, recapPage: next === 1 ? undefined : next })
}
</script>

<template>
  <section class="task-section" aria-labelledby="recap-list-title">
    <h2 id="recap-list-title">{{ t('recaps') }}</h2>
    <LoadState :loading="loading" :error="error" @retry="reload()">
      <template v-if="value">
        <p v-if="!value.items.length" class="empty">{{ t('noRecapsYet') }}</p>
        <ul v-else class="clean-list recap-issues">
          <li v-for="issue in value.items" :key="issue.year">
            <RouterLink :to="{ path: recapUrl(issue.year), query: { recapPage: value.page > 1 ? value.page : undefined } }" class="recap-issue">
              <svg viewBox="0 0 240 240" fill="none" stroke="currentColor" stroke-width="5" aria-hidden="true"><path d="M120 8 220 65v110l-100 57-100-57V65Zm0 0L65 72l-45-7m100-57 55 64 45-7M65 72h110l45 103-100-28-100 28L65 72l55 75 55-75m-55 75v85" /></svg>
              <span><strong>{{ issue.year }}</strong><span>{{ recapPeriod(issue, locale) }}</span></span>
              <span aria-hidden="true">›</span>
            </RouterLink>
          </li>
        </ul>
        <Pager :page="value.page" :total-pages="value.totalPages" @change="changePage" />
      </template>
    </LoadState>
  </section>
</template>

<style scoped>
.recap-issues {display:grid;gap:.7rem}
.recap-issue {display:grid;grid-template-columns:auto minmax(0,1fr) auto;gap:.75rem;align-items:center;padding:.85rem;border-radius:.8rem;background:var(--sheet);color:var(--ink);text-decoration:none;box-shadow:0 2px 8px #332d2710}
.recap-issue:hover {background:var(--tint)}
.recap-issue svg {width:4rem;height:4rem;padding:.65rem;border-radius:.6rem;background:#e8e4d3;color:#625c3d}
.recap-issues li:nth-child(3n+2) svg {background:#e2e7d5;color:#3b5037}
.recap-issues li:nth-child(3n+3) svg {background:#e2dace;color:#5f4b3b}
.recap-issue strong {display:block;font:1.7rem/1.1 Editorial,Georgia,serif}
.recap-issue span span {font-size:.88rem}
</style>

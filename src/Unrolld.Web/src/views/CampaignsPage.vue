<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, ref, watch } from 'vue'
import type { Campaign } from '../api/model.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import { client, viewer } from '../session.ts'
import type { Page } from '../state.ts'
import { encodeId, label, useLoad, useQuery } from '../state.ts'

const query = useQuery()
const name = ref('')
const status = ref('')
const mine = ref(false)
watch(() => query.route.fullPath, () => { name.value = query.read('name'); status.value = query.read('status'); mine.value = query.read('mine') === 'true' }, { immediate: true })
const { value, loading, error, reload } = useLoad(signal => client.request<Page<Campaign>>(query.list('/api/campaigns', { ...query.filters(['name', 'status', 'gameId']), memberUserId: query.read('mine') === 'true' ? viewer.value?.id : undefined, sortBy: 'CreatedAt', sortDirection: 'Desc' }), { signal }), () => query.route.fullPath)
const emptyText = computed(() => query.read('name') || query.read('status') || query.read('mine') ? t('noCampaignsMatchTheseFilters') : t('noCampaignsYet'))
</script>

<template>
  <header class="page-heading heading-row"><h1>{{ t('myCampaigns') }}</h1><RouterLink class="button primary heading-action" to="/catalog">{{ t('startAGame') }}</RouterLink></header>
  <form class="filter-bar" :aria-label="t('campaignFilters')" @submit.prevent="query.set({ name: name || undefined, status: status || undefined, gameId: query.read('gameId') || undefined, mine: mine ? 'true' : undefined })">
    <label>{{ t('name') }} <input v-model="name" type="search" maxlength="200"></label>
    <label>{{ t('status') }} <select v-model="status"><option value="">{{ t('all') }}</option><option v-for="item in ['Ongoing','Paused','Ended']" :key="item" :value="item">{{ label(item) }}</option></select></label>
    <label class="check-line"><input v-model="mine" type="checkbox">{{ t('myParticipation') }}</label>
    <button type="submit">{{ t('apply') }}</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="!value?.items.length" :empty-text="emptyText" @retry="reload()">
    <ul class="record-list clean-list">
      <li v-for="item in value?.items" :key="String(item.id)" class="record">
        <div><h2><RouterLink :to="{ path: `/campaigns/${encodeId(item.id)}/sessions`, query: { from: query.route.fullPath } }">{{ item.name }}</RouterLink></h2><small>{{ item.isOneshot ? t('oneShot2') : t('recurringCampaign') }}</small></div>
        <span class="status">{{ label(item.status) }}</span>
      </li>
    </ul>
    <Pager v-if="value" :page="value.page" :total-pages="value.totalPages" @change="query.toPage" />
  </LoadState>
</template>

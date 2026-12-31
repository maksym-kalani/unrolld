<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, ref, watch } from 'vue'
import type { Campaign } from '../api/model.ts'
import GameName from '../components/GameName.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { useCampaignCreation } from '../forms.ts'
import { client, viewer } from '../session.ts'
import type { Page } from '../state.ts'
import { encodeId, label, useLoad, useQuery } from '../state.ts'

const query = useQuery()
const name = ref('')
const appliedStatus = computed(() => query.read('status') || 'Ongoing')
const status = ref('')
watch(() => query.route.fullPath, () => { name.value = query.read('name'); status.value = appliedStatus.value }, { immediate: true })
const { value, loading, error, reload } = useLoad(signal => client.request<Page<Campaign>>(query.list('/api/campaigns', {
  ...query.filters(['name', 'gameId']), status: appliedStatus.value === 'All' ? undefined : appliedStatus.value,
  memberUserId: viewer.value!.id, sortBy: 'CreatedAt', sortDirection: 'Desc',
}), { signal }), () => query.route.fullPath)
const { creating, startCampaign } = useCampaignCreation(() => reload(true))
const emptyText = computed(() => query.read('name') || appliedStatus.value !== 'All' || query.read('gameId') ? t('noCampaignsMatchTheseFilters') : t('noCampaignsYet'))
</script>

<template>
  <header class="page-heading heading-row"><h1>{{ t('myCampaigns') }}</h1><button type="button" class="primary heading-action" :disabled="creating" @click="startCampaign()">{{ creating ? t('sending') : t('createCampaign') }}</button></header>
  <form class="filter-bar list-controls" :aria-label="t('campaignFilters')" @submit.prevent="query.set({ name: name || undefined, status, gameId: query.read('gameId') || undefined })">
    <details>
      <summary>{{ t('filters') }}</summary>
      <div class="filter-fields">
        <label>{{ t('name') }} <input v-model="name" type="search" maxlength="200"></label>
        <label>{{ t('status') }} <select v-model="status"><option value="All">{{ t('all') }}</option><option v-for="item in ['Ongoing','Paused','Ended']" :key="item" :value="item">{{ label(item) }}</option></select></label>
      </div>
    </details>
    <button type="submit" class="primary">{{ t('apply') }}</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="!value?.items.length" :empty-text="emptyText" @retry="reload()">
    <ul class="record-list clean-list">
      <li v-for="item in value?.items" :key="String(item.id)" class="record">
        <RouterLink class="identity campaign-link" :to="{ path: `/campaigns/${encodeId(item.id)}/sessions`, query: { from: query.route.fullPath } }">
          <ProtectedImage v-if="item.pictureId" :file="item.pictureId" variant="campaign-thumbnail" />
          <div><h2><GameName :name="item.name" :logo="item.gameLogoId" /></h2><small>{{ item.isOneshot ? t('oneShot2') : t('recurringCampaign') }}</small></div>
        </RouterLink>
        <span class="status">{{ label(item.status) }}</span>
      </li>
    </ul>
    <Pager v-if="value" :page="value.page" :total-pages="value.totalPages" @change="query.toPage" />
  </LoadState>
</template>

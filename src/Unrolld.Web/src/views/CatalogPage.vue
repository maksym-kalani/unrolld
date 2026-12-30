<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, ref, watch } from 'vue'
import type { Game } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import StaffTabs from '../components/StaffTabs.vue'
import { editGame } from '../forms.ts'
import { client } from '../session.ts'
import { dateTime, encodeId, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const manage = computed(() => query.route.meta.staff === true)
const name = ref('')
const tags = ref('')
const state = ref('Active')
const sort = ref('Name')
const direction = ref('Asc')
watch(() => query.route.fullPath, () => {
  name.value = query.read('name'); tags.value = query.read('tags'); state.value = (manage.value && query.read('state')) || 'Active'
  sort.value = query.read('sortBy') || 'Name'; direction.value = query.read('sortDirection') || 'Asc'
}, { immediate: true })
const { value, loading, error, reload } = useLoad(signal => client.request<Page<Game>>(query.list('/api/games', {
  ...query.filters(['name', 'sortBy', 'sortDirection']), tags: query.read('tags').split(',').filter(Boolean), state: manage.value ? query.read('state') || 'Active' : 'Active',
}), { signal }), () => query.route.fullPath)
function apply() {
  return query.set({ name: name.value || undefined, tags: state.value === 'Active' && tags.value ? tags.value : undefined, state: manage.value && state.value !== 'Active' ? state.value : undefined, sortBy: state.value !== 'Active' && !['Name','CreatedAt'].includes(sort.value) ? 'Name' : sort.value, sortDirection: direction.value })
}
function restore(game: Game) {
  openCommand({ title: t('restoreGame'), submit: t('restoreGame'), description: game.name, path: `/api/games/${encodeId(game.id)}/restore`, method: 'POST', refreshed: () => reload(), reconcile: () => reload() })
}
</script>

<template>
  <header class="page-heading"><div class="heading-row"><h1>{{ manage ? t('catalogManagement') : t('gameCatalog') }}</h1><button v-if="manage" class="primary" type="button" @click="editGame(undefined, () => reload(), () => reload())">{{ t('addGame') }}</button></div></header>
  <StaffTabs v-if="manage" />
  <form class="filter-bar" :aria-label="t('catalogFilters')" @submit.prevent="apply">
    <label>{{ t('name') }} <input v-model="name" type="search" maxlength="200"></label>
    <label v-if="manage">{{ t('status') }} <select v-model="state"><option value="Active">{{ t('active2') }}</option><option value="Deleted">{{ t('deleted') }}</option><option value="All">{{ t('all') }}</option></select></label>
    <label v-if="state === 'Active'">{{ t('commaSeparatedTags') }} <input v-model="tags" type="text" maxlength="500"></label>
    <label>{{ t('sortBy') }} <select v-model="sort"><option value="Name">{{ t('name') }}</option><option value="CreatedAt">{{ t('dateAdded') }}</option><template v-if="state === 'Active'"><option value="AverageRating">{{ t('rating') }}</option><option value="RatingCount">{{ t('numberOfRatings') }}</option><option value="FavoriteCount">{{ t('favorites') }}</option><option value="WishlistCount">{{ t('wishlist') }}</option></template></select></label>
    <label>{{ t('order') }} <select v-model="direction"><option value="Asc">{{ t('ascending') }}</option><option value="Desc">{{ t('descending') }}</option></select></label>
    <button type="submit">{{ t('apply') }}</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="!value?.items.length" :empty-text="query.read('name') || query.read('tags') ? t('noGamesMatchTheseFilters') : t('thereAreNoGamesWithThis')" @retry="reload()">
    <ul class="record-list clean-list"><li v-for="game in value?.items" :key="String(game.id)" class="record">
      <div class="identity"><ProtectedImage v-if="!game.deleted_at" :file="game.logoId" variant="game-logo" :fallback="game.name.slice(0, 1)"/><div><h2><span v-if="game.deleted_at">{{ game.name }}</span><RouterLink v-else :to="{ path: `${manage ? '/staff/catalog' : '/games'}/${encodeId(game.id)}`, query: { from: query.route.fullPath } }">{{ game.name }}</RouterLink></h2><p v-if="game.tags.length" class="small">{{ game.tags.join(', ') }}</p><p v-if="game.deleted_at" class="small">{{ t('deleted2') }} {{ dateTime(game.deleted_at) }}</p></div></div>
      <button v-if="manage && game.deleted_at" type="button" @click="restore(game)">{{ t('restore') }}</button>
      <span v-else-if="game.ratingSummary?.averageRating != null">{{ game.ratingSummary.averageRating }} / 5</span>
    </li></ul>
    <Pager v-if="value" :page="value.page" :total-pages="value.totalPages" @change="query.toPage" />
  </LoadState>
</template>

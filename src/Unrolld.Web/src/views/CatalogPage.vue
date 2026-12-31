<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, ref, watch } from 'vue'
import type { Game } from '../api/model.ts'
import GameName from '../components/GameName.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import StaffTabs from '../components/StaffTabs.vue'
import { editGame } from '../forms.ts'
import { client, identity, notice } from '../session.ts'
import { asId, dateTime, encodeId, useDirectAction, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const props = defineProps<{ collection?: 'favorites' | 'wishlist' }>()
const query = useQuery()
const manage = computed(() => query.route.meta.staff === true)
const name = ref('')
const tags = ref('')
const state = ref('Active')
const sort = ref('Name')
const direction = ref('Asc')
watch(() => query.route.fullPath, () => {
  name.value = query.read('name'); tags.value = query.read('tags'); state.value = (manage.value && query.read('state')) || 'Active'
  sort.value = query.read('sortBy') || (props.collection ? 'AddedAt' : 'Name')
  direction.value = query.read('sortDirection') || (props.collection ? 'Desc' : 'Asc')
}, { immediate: true })
const { value, loading, error, reload } = useLoad(signal => client.request<Page<Game>>(query.list('/api/games', {
  ...(props.collection ? { [props.collection === 'favorites' ? 'favoriteUserId' : 'wishlistUserId']: asId(query.route.params.id) } : {}),
  name: query.read('name'), sortBy: sort.value, sortDirection: direction.value, tags: query.read('tags').split(',').filter(Boolean), state: manage.value ? query.read('state') || 'Active' : 'Active',
}), { signal }), () => query.route.fullPath)
function apply() {
  return query.set({ from: props.collection ? query.read('from') || undefined : undefined, name: name.value || undefined, tags: state.value === 'Active' && tags.value ? tags.value : undefined, state: manage.value && state.value !== 'Active' ? state.value : undefined, sortBy: state.value !== 'Active' && !['Name','CreatedAt'].includes(sort.value) ? 'Name' : sort.value, sortDirection: direction.value })
}
const uploading = ref(false)
function addGame() {
  const epoch = identity.value
  const source = query.route.fullPath
  editGame(undefined, async (game, images) => {
    const failed: string[] = []
    uploading.value = true
    try {
      for (const image of images) {
        if (identity.value !== epoch) return
        try { await client.request(`/api/games/${encodeId(game.id)}/${image.slot}`, { method: 'POST', body: image.body }) }
        catch { failed.push(image.label) }
      }
      if (identity.value !== epoch) return
      if (failed.length) {
        notice.value = t('gameUploadFailed', { p1: failed.join(', ') })
        if (source === query.route.fullPath) await query.router.push({ path: `/staff/catalog/${encodeId(game.id)}`, query: { from: source } })
      } else if (source === query.route.fullPath) await reload()
    } finally { uploading.value = false }
  }, () => reload())
}
const { run, busy } = useDirectAction(() => reload())
</script>

<template>
  <header v-if="!collection" class="page-heading"><div class="heading-row"><h1>{{ manage ? t('catalogManagement') : t('gameCatalog') }}</h1><button v-if="manage" class="primary" type="button" :disabled="uploading" @click="addGame">{{ uploading ? t('sending') : t('addGame') }}</button></div></header>
  <StaffTabs v-if="manage" />
  <form class="filter-bar list-controls" :aria-label="t('catalogFilters')" @submit.prevent="apply">
    <details>
      <summary>{{ t('filters') }}</summary>
      <div class="filter-fields">
        <label>{{ t('name') }} <input v-model="name" type="search" maxlength="200"></label>
        <label v-if="manage">{{ t('status') }} <select v-model="state"><option value="Active">{{ t('active2') }}</option><option value="Deleted">{{ t('deleted') }}</option><option value="All">{{ t('all') }}</option></select></label>
        <label v-if="state === 'Active'">{{ t('commaSeparatedTags') }} <input v-model="tags" type="text" maxlength="500"></label>
      </div>
    </details>
    <details>
      <summary>{{ t('sorting') }}</summary>
      <div class="filter-fields">
        <label>{{ t('sortBy') }} <select v-model="sort"><option value="Name">{{ t('name') }}</option><option v-if="collection" value="AddedAt">{{ t('selectionDate') }}</option><option value="CreatedAt">{{ collection ? t('catalogDate') : t('dateAdded') }}</option><template v-if="state === 'Active'"><option value="AverageRating">{{ t('rating') }}</option><option value="RatingCount">{{ t('numberOfRatings') }}</option><option value="FavoriteCount">{{ t('favorites') }}</option><option value="WishlistCount">{{ t('wishlist') }}</option></template></select></label>
        <label>{{ t('order') }} <select v-model="direction"><option value="Asc">{{ t('ascending') }}</option><option value="Desc">{{ t('descending') }}</option></select></label>
      </div>
    </details>
    <button type="submit" class="primary">{{ t('apply') }}</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="!value?.items.length" :empty-text="query.read('name') || query.read('tags') ? t('noGamesMatchTheseFilters') : collection ? t('theListIsEmpty') : t('thereAreNoGamesWithThis')" @retry="reload()">
    <ul class="catalog-grid clean-list">
      <li v-for="game in value?.items" :key="String(game.id)" class="catalog-card">
        <ProtectedImage v-if="game.artworkId && !game.deleted_at" :file="game.artworkId" variant="card-cover" :alt="t('artwork2', { p1: game.name })" />
        <h2><GameName :name="game.name" :logo="game.deleted_at ? null : game.logoId" /></h2>
        <div v-if="game.tags.length" class="tags"><span v-for="tag in game.tags" :key="tag">{{ tag }}</span></div>
        <p v-if="game.description" class="card-description">{{ game.description }}</p>
        <div class="actions">
          <template v-if="manage && game.deleted_at">
            <small>{{ t('deleted2') }} {{ dateTime(game.deleted_at) }}</small>
            <button type="button" :disabled="busy" @click="run(`/api/games/${encodeId(game.id)}/restore`, 'POST')">{{ t('restore') }}</button>
          </template>
          <template v-else>
            <span v-if="game.ratingSummary?.averageRating != null">★ {{ game.ratingSummary.averageRating }} / 5</span>
            <RouterLink class="button primary" :aria-label="`${t('goToGame')}: ${game.name}`" :to="{ path: `${manage ? '/staff/catalog' : '/games'}/${encodeId(game.id)}`, query: { from: query.route.fullPath } }">{{ t('goToGame') }}</RouterLink>
          </template>
        </div>
      </li>
    </ul>
    <Pager v-if="value" :page="value.page" :total-pages="value.totalPages" @change="query.toPage" />
  </LoadState>
</template>

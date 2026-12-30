<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { Game } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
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
  openCommand({ title: 'Відновити гру', submit: 'Відновити гру', description: game.name, path: `/api/games/${encodeId(game.id)}/restore`, method: 'POST', refreshed: () => reload(), reconcile: () => reload() })
}
</script>

<template>
  <header class="page-heading"><div class="heading-row"><h1>{{ manage ? 'Керування каталогом' : 'Каталог ігор' }}</h1><button v-if="manage" class="primary" type="button" @click="editGame(undefined, () => reload(), () => reload())">Додати гру</button></div></header>
  <form class="filter-bar" aria-label="Фільтри каталогу" @submit.prevent="apply">
    <label>Назва <input v-model="name" type="search" maxlength="200"></label>
    <label v-if="manage">Стан <select v-model="state"><option value="Active">Активні</option><option value="Deleted">Видалені</option><option value="All">Усі</option></select></label>
    <label v-if="state === 'Active'">Теги через кому <input v-model="tags" type="text" maxlength="500"></label>
    <label>Сортування <select v-model="sort"><option value="Name">Назва</option><option value="CreatedAt">Дата додавання</option><template v-if="state === 'Active'"><option value="AverageRating">Оцінка</option><option value="RatingCount">Кількість оцінок</option><option value="FavoriteCount">Улюблені</option><option value="WishlistCount">Бажані</option></template></select></label>
    <label>Порядок <select v-model="direction"><option value="Asc">За зростанням</option><option value="Desc">За спаданням</option></select></label>
    <button type="submit">Застосувати</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="!value?.items.length" :empty-text="query.read('name') || query.read('tags') ? 'За цими умовами ігор немає' : 'У каталозі немає ігор для цього стану'" @retry="reload()">
    <ul class="record-list clean-list"><li v-for="game in value?.items" :key="String(game.id)" class="record">
      <div class="identity"><ProtectedImage v-if="!game.deleted_at" :file="game.logoId" variant="game-logo" :fallback="game.name.slice(0, 1)"/><div><h2><span v-if="game.deleted_at">{{ game.name }}</span><RouterLink v-else :to="{ path: `${manage ? '/staff/catalog' : '/games'}/${encodeId(game.id)}`, query: { from: query.route.fullPath } }">{{ game.name }}</RouterLink></h2><p v-if="game.tags.length" class="small">{{ game.tags.join(', ') }}</p><p v-if="game.deleted_at" class="small">Видалено {{ dateTime(game.deleted_at) }}</p></div></div>
      <button v-if="manage && game.deleted_at" type="button" @click="restore(game)">Відновити</button>
      <span v-else-if="game.ratingSummary?.averageRating != null">{{ game.ratingSummary.averageRating }} / 5</span>
    </li></ul>
    <Pager v-if="value" :page="value.page" :total-pages="value.totalPages" @change="query.toPage" />
  </LoadState>
</template>

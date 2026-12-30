<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { User } from '../api/model.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { client } from '../session.ts'
import { encodeId, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const search = ref('')
const relation = computed(() => query.read('relation'))
watch(() => query.route.fullPath, () => { search.value = query.read('search') }, { immediate: true })
const { value, loading, error, reload } = useLoad(signal => client.request<Page<User>>(query.list('/api/users', { search: query.read('search'), following: relation.value === 'following' || undefined, followers: relation.value === 'followers' || undefined }), { signal }), () => query.route.fullPath)
</script>

<template>
  <header class="page-heading"><h1>Люди</h1></header>
  <nav class="local-tabs" aria-label="Зв’язки"><RouterLink to="/users" :aria-current="!relation ? 'page' : undefined">Усі</RouterLink><RouterLink to="/users?relation=following" :aria-current="relation === 'following' ? 'page' : undefined">Я стежу</RouterLink><RouterLink to="/users?relation=followers" :aria-current="relation === 'followers' ? 'page' : undefined">Стежать за мною</RouterLink></nav>
  <form class="filter-bar" aria-label="Пошук людей" @submit.prevent="query.set({ search: search || undefined, relation: relation || undefined })"><label>Ім’я <input v-model="search" type="search" maxlength="256"></label><button type="submit">Знайти</button></form>
  <LoadState :loading="loading" :error="error" :empty="!value?.items.length" :empty-text="search ? 'За цим іменем нікого немає' : 'У цьому списку ще нікого немає'" @retry="reload()">
    <ul class="record-list clean-list"><li v-for="item in value?.items" :key="String(item.id)" class="record identity"><ProtectedImage :file="item.profilePictureId" variant="avatar" :fallback="item.userName.slice(0, 1)"/><h2><RouterLink :to="{ path: `/users/${encodeId(item.id)}`, query: { from: query.route.fullPath } }">{{ item.userName }}</RouterLink></h2></li></ul>
    <Pager v-if="value" :page="value.page" :total-pages="value.totalPages" @change="query.toPage" />
  </LoadState>
</template>

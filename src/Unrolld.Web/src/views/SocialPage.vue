<script setup lang="ts">
import { computed, watch } from 'vue'
import { wireId } from '../api/client.ts'
import type { FeedEvent, Invitation, Notification } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { client } from '../session.ts'
import { dateOnly, dateTime, encodeId, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const section = computed(() => query.route.path.slice(1))
const pageLabel = computed(() => section.value === 'feed' ? 'Стрічка' : section.value === 'invitations' ? 'Запрошення' : 'Сповіщення')
const filter = computed(() => query.read('filter') === 'all' ? 'all' : 'unseen')
const { value, loading, error, reload } = useLoad(async signal => {
  if (section.value === 'feed') return { mode: 'feed' as const, page: await client.request<Page<FeedEvent>>(query.list('/api/feed'), { signal }) }
  if (section.value === 'invitations') return { mode: 'invitations' as const, page: await client.request<Page<Invitation>>(query.list('/api/users/me/invitations'), { signal }) }
  return { mode: 'notifications' as const, page: await client.request<Page<Notification>>(query.list('/api/notifications', { filter: filter.value }), { signal }) }
}, () => query.route.fullPath)
watch(value, result => {
  if (!result || result.mode !== section.value || result.page.items.length || query.page() <= 1) return
  const page = Math.min(query.page() - 1, Math.max(1, result.page.totalPages))
  void query.router.replace({ path: query.route.path, query: { ...query.route.query, page: page === 1 ? undefined : page } })
})
function feedText(item: FeedEvent) {
  const context = item.context
  switch (item.kind) {
    case 'ReviewPosted': return `Новий відгук про ${context.gameName ?? 'гру'}`
    case 'CampaignJoined': return `Приєднання до кампанії ${context.campaignName ?? ''}`
    case 'CampaignCompleted': return `Участь у завершеній кампанії ${context.campaignName ?? ''}`
    case 'GameFirstPlayed': return `Перша врахована гра в ${context.gameName ?? 'систему'}`
    default: return 'Активність користувача'
  }
}
function feedTarget(item: FeedEvent) {
  const context = item.context
  if (item.kind === 'ReviewPosted' && context.gameId && context.reviewId) return { path: `/games/${encodeId(context.gameId)}/reviews/${encodeId(context.reviewId)}`, query: { authorId: encodeId(item.userId) } }
  if (item.kind === 'GameFirstPlayed' && context.gameId) return { path: `/games/${encodeId(context.gameId)}` }
  if (context.campaignId) return { path: `/campaigns/${encodeId(context.campaignId)}/about` }
  return null
}
function notificationTarget(item: Notification) {
  const context = item.context
  if (item.kind === 'InvitationReceived') return '/invitations'
  if (item.kind === 'NewFollower' && context.actorUserId) return `/users/${encodeId(context.actorUserId)}`
  if (context.campaignId && context.sessionId) return `/campaigns/${encodeId(context.campaignId)}/sessions/${encodeId(context.sessionId)}`
  if (context.campaignId) return `/campaigns/${encodeId(context.campaignId)}/history`
  return null
}
function respond(item: Invitation, decision: 'accept' | 'decline') {
  const title = decision === 'accept' ? 'Прийняти запрошення' : 'Відхилити запрошення'
  openCommand({ title, submit: title, description: item.campaignName, path: `/api/users/me/campaign-invitations/${encodeId(item.id)}/response`, method: 'PUT', body: () => ({ decision }), refreshed: () => reload(), reconcile: () => reload() })
}
function seen(items: Notification[]) {
  const ids = items.filter(item => !item.isSeen).map(item => wireId(item.id))
  if (!ids.length) return
  openCommand({ title: 'Позначити прочитаним', submit: 'Позначити прочитаним', path: '/api/notifications/seen', method: 'POST', body: () => ({ notificationIds: ids }), refreshed: () => { window.dispatchEvent(new Event('unrolld-notifications-updated')); return reload() }, reconcile: () => reload() })
}
</script>

<template>
  <header class="page-heading"><h1>{{ pageLabel }}</h1></header>
  <nav v-if="section === 'notifications'" class="local-tabs" aria-label="Фільтр сповіщень"><RouterLink to="/notifications" :aria-current="filter === 'unseen' ? 'page' : undefined">Непрочитані</RouterLink><RouterLink to="/notifications?filter=all" :aria-current="filter === 'all' ? 'page' : undefined">Усі</RouterLink></nav>
  <LoadState :loading="loading" :error="error" :empty="!value?.page.items.length" :empty-text="section === 'feed' ? 'Нової активності ще немає' : section === 'invitations' ? 'Немає вхідних запрошень' : 'Сповіщень тут немає'" @retry="reload()">
    <ol v-if="value?.mode === 'feed'" class="record-list clean-list">
      <li v-for="(item, index) in value.page.items" :key="index" class="record feed-record"><ProtectedImage :file="item.profilePictureId" variant="avatar" :fallback="item.userName.slice(0, 1)"/><article><div class="feed-byline"><RouterLink :to="`/users/${encodeId(item.userId)}`">{{ item.userName }}</RouterLink><time v-if="item.playedOn" :datetime="item.playedOn">{{ dateOnly(item.playedOn) }}</time><time v-else-if="item.recordedAt" :datetime="item.recordedAt">{{ dateTime(item.recordedAt) }}</time></div><h2><RouterLink v-if="feedTarget(item)" :to="feedTarget(item)!">{{ feedText(item) }}</RouterLink><span v-else>{{ feedText(item) }}</span></h2></article></li>
    </ol>
    <ul v-else-if="value?.mode === 'invitations'" class="record-list clean-list">
      <li v-for="item in value.page.items" :key="String(item.id)" class="record"><div><h2><RouterLink :to="`/campaigns/${encodeId(item.campaignId)}/about`">{{ item.campaignName }}</RouterLink></h2><small>{{ item.senderUsername ?? 'Профіль відправника недоступний' }} · {{ dateTime(item.createdAt) }}</small></div><div class="actions"><button type="button" @click="respond(item, 'accept')">Прийняти</button><button type="button" @click="respond(item, 'decline')">Відхилити</button></div></li>
    </ul>
    <template v-else-if="value?.mode === 'notifications'"><div v-if="value.page.items.some(item => !item.isSeen)" class="actions"><button type="button" @click="seen(value.page.items)">Позначити цю сторінку прочитаною</button></div><ul class="record-list clean-list"><li v-for="item in value.page.items" :key="String(item.id)" class="record"><div><h2><RouterLink v-if="notificationTarget(item)" :to="notificationTarget(item)!">{{ item.title }}</RouterLink><span v-else>{{ item.title }}</span></h2><p>{{ item.description }}</p><time :datetime="item.createdAt">{{ dateTime(item.createdAt) }}</time></div><button v-if="!item.isSeen" type="button" @click="seen([item])">Позначити прочитаним</button></li></ul></template>
    <Pager v-if="value" :page="value.page.page" :total-pages="value.page.totalPages" @change="query.toPage" />
  </LoadState>
</template>

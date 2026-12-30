<script setup lang="ts">
import { computed, watch } from 'vue'
import { apiPath, wireId } from '../api/client.ts'
import type { FeedEvent, Invitation, Notification } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import InvitationCard from '../components/InvitationCard.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { notificationText, t } from '../i18n/index.ts'
import { client } from '../session.ts'
import { dateOnly, dateTime, encodeId, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const isFeed = computed(() => query.route.path === '/feed')
const filter = computed(() => query.read('filter') === 'all' ? 'all' : 'unseen')
const invitationPage = computed(() => query.page('invitationPage'))
const { value, loading, error, reload } = useLoad(async signal => {
  if (isFeed.value) return { mode: 'feed' as const, page: await client.request<Page<FeedEvent>>(query.list('/api/feed'), { signal }) }
  const [page, invitations] = await Promise.all([
    client.request<Page<Notification>>(query.list('/api/notifications', { filter: filter.value }), { signal }),
    client.request<Page<Invitation>>(apiPath('/api/users/me/invitations', { page: invitationPage.value }), { signal }),
  ])
  return { mode: 'notifications' as const, page, invitations }
}, () => query.route.fullPath)
const fromPendingList = computed(() => {
  if (value.value?.mode !== 'notifications') return []
  const inline = new Set(value.value.page.items.flatMap(item => item.pendingInvitation ? [String(item.pendingInvitation.id)] : []))
  return value.value.invitations.items.filter(invitation => !inline.has(String(invitation.id)))
})
watch(value, result => {
  if (!result) return
  const current = query.page()
  const page = !result.page.items.length && current > 1 ? Math.min(current - 1, Math.max(1, result.page.totalPages)) : current
  const currentInvitation = invitationPage.value
  const pending = result.mode === 'notifications' && !result.invitations.items.length && currentInvitation > 1
    ? Math.min(currentInvitation - 1, Math.max(1, result.invitations.totalPages)) : currentInvitation
  if (page === current && pending === currentInvitation) return
  void query.router.replace({ path: query.route.path, query: { ...query.route.query, page: page === 1 ? undefined : page, invitationPage: pending === 1 ? undefined : pending } })
})
function invitationPageTo(page: number) {
  return query.router.push({ path: query.route.path, query: { ...query.route.query, invitationPage: page === 1 ? undefined : page } })
}
function feedText(item: FeedEvent) {
  const context = item.context
  switch (item.kind) {
    case 'ReviewPosted': return t('newReviewOf', { p1: context.gameName ?? t('aGame') })
    case 'CampaignJoined': return t('joinedTheCampaign', { p1: context.campaignName ?? '' })
    case 'CampaignCompleted': return t('participatedInTheCompletedCampaign', { p1: context.campaignName ?? '' })
    case 'GameFirstPlayed': return t('firstRecordedGameIn', { p1: context.gameName ?? t('aGameSystem') })
    default: return t('userActivity')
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
  if (item.kind === 'InvitationReceived') return null
  if (item.kind === 'NewFollower' && context.actorUserId) return `/users/${encodeId(context.actorUserId)}`
  if (context.campaignId && context.sessionId) return `/campaigns/${encodeId(context.campaignId)}/sessions/${encodeId(context.sessionId)}`
  if (context.campaignId) return `/campaigns/${encodeId(context.campaignId)}/history`
  return null
}
function respond(item: Invitation, decision: 'accept' | 'decline') {
  const title = decision === 'accept' ? t('acceptInvitation') : t('declineInvitation')
  openCommand({ title, submit: title, description: item.campaignName, path: `/api/users/me/campaign-invitations/${encodeId(item.id)}/response`, method: 'PUT', body: () => ({ decision }), refreshed: () => reload(), reconcile: () => reload() })
}
function seen(items: Notification[]) {
  const ids = items.filter(item => !item.isSeen).map(item => wireId(item.id))
  if (!ids.length) return
  openCommand({ title: t('markAsRead'), submit: t('markAsRead'), path: '/api/notifications/seen', method: 'POST', body: () => ({ notificationIds: ids }), refreshed: () => { window.dispatchEvent(new Event('unrolld-notifications-updated')); return reload() }, reconcile: () => reload() })
}
</script>

<template>
  <header class="page-heading"><h1>{{ isFeed ? t('feed') : t('notifications') }}</h1></header>
  <nav v-if="!isFeed" class="local-tabs" :aria-label="t('notificationFilters')"><RouterLink to="/notifications" :aria-current="filter === 'unseen' ? 'page' : undefined">{{ t('unread') }}</RouterLink><RouterLink to="/notifications?filter=all" :aria-current="filter === 'all' ? 'page' : undefined">{{ t('all') }}</RouterLink></nav>
  <LoadState :loading="loading" :error="error" :empty="!value?.page.items.length && !fromPendingList.length" :empty-text="isFeed ? t('noNewActivityYet') : t('noNotificationsHere')" @retry="reload()">
    <ol v-if="value?.mode === 'feed'" class="record-list clean-list">
      <li v-for="(item, index) in value.page.items" :key="index" class="record feed-record"><ProtectedImage :file="item.profilePictureId" variant="avatar" :fallback="item.userName.slice(0, 1)"/><article><div class="feed-byline"><RouterLink :to="`/users/${encodeId(item.userId)}`">{{ item.userName }}</RouterLink><time v-if="item.playedOn" :datetime="item.playedOn">{{ dateOnly(item.playedOn) }}</time><time v-else-if="item.recordedAt" :datetime="item.recordedAt">{{ dateTime(item.recordedAt) }}</time></div><h2><RouterLink v-if="feedTarget(item)" :to="feedTarget(item)!">{{ feedText(item) }}</RouterLink><span v-else>{{ feedText(item) }}</span></h2></article></li>
    </ol>
    <template v-else-if="value?.mode === 'notifications'">
      <section v-if="fromPendingList.length || value.invitations.totalPages > 1" class="task-section" aria-labelledby="pending-invitations">
        <h2 id="pending-invitations">{{ t('awaitingAResponse') }}</h2>
        <ul v-if="fromPendingList.length" class="record-list clean-list"><li v-for="item in fromPendingList" :key="String(item.id)" class="record"><InvitationCard :invitation="item" @respond="respond(item, $event)"/></li></ul>
        <Pager :page="value.invitations.page" :total-pages="value.invitations.totalPages" @change="invitationPageTo" />
      </section>
      <div v-if="value.page.items.some(item => !item.isSeen)" class="actions"><button type="button" @click="seen(value.page.items)">{{ t('markThisPageAsRead') }}</button></div>
      <ul v-if="value.page.items.length" class="record-list clean-list">
        <li v-for="item in value.page.items" :key="String(item.id)" class="record">
          <div>
            <template v-if="item.pendingInvitation"><p class="eyebrow">{{ notificationText(item, 'title') }}</p><InvitationCard :invitation="item.pendingInvitation" @respond="respond(item.pendingInvitation!, $event)"/></template>
            <template v-else><h2><RouterLink v-if="notificationTarget(item)" :to="notificationTarget(item)!">{{ notificationText(item, 'title') }}</RouterLink><span v-else>{{ notificationText(item, 'title') }}</span></h2><p>{{ notificationText(item, 'description') }}</p><time :datetime="item.createdAt">{{ dateTime(item.createdAt) }}</time></template>
          </div>
          <button v-if="!item.isSeen" type="button" @click="seen([item])">{{ t('markAsRead') }}</button>
        </li>
      </ul>
    </template>
    <Pager v-if="value" :page="value.page.page" :total-pages="value.page.totalPages" @change="query.toPage" />
  </LoadState>
</template>

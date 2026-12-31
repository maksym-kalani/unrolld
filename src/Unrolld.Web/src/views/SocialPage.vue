<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { apiPath, wireId } from '../api/client.ts'
import type { FeedEvent, Invitation, Notification } from '../api/model.ts'
import { markAllSeen } from '../notifications.ts'
import EventSentence from '../components/EventSentence.vue'
import InvitationCard from '../components/InvitationCard.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import { t } from '../i18n/index.ts'
import { client, identity, notice } from '../session.ts'
import { dateOnly, encodeId, errorText, instanceTime, same, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

defineProps<{ unreadCount?: number | null }>()
const query = useQuery()
const isFeed = computed(() => query.route.path === '/feed')
const filter = computed(() => query.read('filter') === 'all' ? 'all' : 'unseen')
const invitationPage = computed(() => query.page('invitationPage'))
const { value: invitations, loading: pendingLoading, error: pendingError, reload: reloadInvitations } = useLoad(async signal => {
  if (isFeed.value) return null
  return client.request<Page<Invitation>>(apiPath('/api/users/me/invitations', { page: invitationPage.value }), { signal })
}, () => `${query.route.path}:${filter.value}:${invitationPage.value}`)
const { value, loading, error, reload } = useLoad(async signal => {
  if (isFeed.value) return { mode: 'feed' as const, page: await client.request<Page<FeedEvent>>(query.list('/api/feed'), { signal }) }
  const page = await client.request<Page<Notification>>(apiPath('/api/notifications', { filter: filter.value, page: filter.value === 'all' ? query.page() : 1 }), { signal })
  return { mode: 'notifications' as const, page }
}, () => `${query.route.path}:${filter.value}:${query.page()}`)
const fromPendingList = computed(() => {
  if (!invitations.value) return []
  const items = value.value?.mode === 'notifications' ? value.value.page.items : []
  const inline = new Set(items.flatMap(item => item.pendingInvitation ? [String(item.pendingInvitation.id)] : []))
  return invitations.value.items.filter(invitation => !inline.has(String(invitation.id)))
})
function correctPage(key: string, page?: Page<unknown> | null) {
  if (!page || page.items.length || page.page <= 1) return
  const next = Math.min(page.page - 1, Math.max(1, page.totalPages))
  void query.router.replace({ path: query.route.path, query: { ...query.route.query, [key]: next === 1 ? undefined : next } })
}
watch(value, result => correctPage('page', result?.page))
watch(invitations, result => correctPage('invitationPage', result))
function invitationPageTo(page: number) {
  return query.router.push({ path: query.route.path, query: { ...query.route.query, invitationPage: page === 1 ? undefined : page } })
}
const responding = ref(false)
async function respond(item: Invitation, decision: 'accept' | 'decline') {
  const current = value.value
  if (responding.value || current?.mode !== 'notifications') return
  responding.value = true
  const epoch = identity.value
  try {
    await client.request(`/api/users/me/campaign-invitations/${encodeId(item.id)}/response`, { method: 'PUT', body: { decision } })
    if (epoch !== identity.value || query.route.path !== '/notifications') return
    const result = value.value
    if (result?.mode === 'notifications') {
      for (const entry of result.page.items) {
        if (same(entry.pendingInvitation?.id, item.id)) delete entry.pendingInvitation
      }
      value.value = { ...result }
    }
    notice.value = t(decision === 'accept' ? 'inviteAccepted' : 'inviteDeclined', { p1: item.campaignName })
    await reloadInvitations()
  } catch (failure) {
    if (epoch === identity.value && query.route.path === '/notifications') {
      notice.value = errorText(failure)
      await Promise.all([reload(), reloadInvitations()])
    }
  } finally { responding.value = false }
}
const marking = ref(false)
const remaining = ref(0)
const readError = ref<{ message: string; all: boolean }>()
watch(() => value.value?.page, () => {
  const current = value.value
  if (current?.mode !== 'notifications') return
  marking.value = false
  remaining.value = current.page.totalCount
  void seen(false)
}, { flush: 'post' })
async function seen(all: boolean) {
  const current = value.value
  if (marking.value || current?.mode !== 'notifications') return
  const page = current.page
  const epoch = identity.value
  const active = () => epoch === identity.value && query.route.path === '/notifications' && value.value?.page === page
  const mark = async (notificationIds: bigint[]) => {
    if (!active()) throw new DOMException('Page changed', 'AbortError')
    await client.request('/api/notifications/seen', { method: 'POST', body: { notificationIds } })
  }
  marking.value = true
  readError.value = undefined
  try {
    if (all) {
      await markAllSeen(() => {
        if (!active()) throw new DOMException('Page changed', 'AbortError')
        return client.request<Page<Notification>>('/api/notifications?filter=unseen&pageSize=100')
      }, mark)
    } else {
      const ids = page.items.filter(item => !item.isSeen).map(item => wireId(item.id))
      if (ids.length) await mark(ids)
    }
    if (active()) remaining.value = all ? 0 : Math.max(0, page.totalCount - page.items.length)
  } catch (failure) {
    if (active()) readError.value = { message: errorText(failure), all }
  } finally {
    if (active()) marking.value = false
    if (epoch === identity.value) window.dispatchEvent(new Event('unrolld-notifications-updated'))
  }
}
</script>

<template>
  <header class="page-heading"><h1>{{ isFeed ? t('feed') : t('notifications') }}</h1></header>
  <nav v-if="!isFeed" class="local-tabs" :aria-label="t('notificationFilters')"><RouterLink to="/notifications" :aria-current="filter === 'unseen' ? 'page' : undefined">{{ t('unread') }}</RouterLink><RouterLink to="/notifications?filter=all" :aria-current="filter === 'all' ? 'page' : undefined">{{ t('all') }}</RouterLink></nav>
  <p v-if="pendingError" role="alert">{{ errorText(pendingError) }} <button type="button" @click="reloadInvitations()">{{ t('tryAgain') }}</button></p>
  <LoadState :loading="loading" :error="error" :empty="!value?.page.items.length && !fromPendingList.length && !pendingLoading && !pendingError" :empty-text="isFeed ? t('noNewActivityYet') : t('noNotificationsHere')" @retry="reload()">
    <ol v-if="value?.mode === 'feed'" class="record-list clean-list">
      <li v-for="(item, index) in value.page.items" :key="index" class="record event-card">
        <EventSentence :item="item" />
        <small>
          <time v-if="item.playedOn" :datetime="item.playedOn">{{ dateOnly(item.playedOn) }}</time>
          <time v-else-if="item.recordedAt && item.recordedAtLocal" :datetime="item.recordedAt">{{ instanceTime(item.recordedAtLocal) }}</time>
        </small>
      </li>
    </ol>
    <template v-else-if="value?.mode === 'notifications'">
      <section v-if="invitations && (fromPendingList.length || invitations.totalPages > 1)" class="task-section" aria-labelledby="pending-invitations">
        <h2 id="pending-invitations">{{ t('awaitingAResponse') }}</h2>
        <ul v-if="fromPendingList.length" class="record-list clean-list"><li v-for="item in fromPendingList" :key="String(item.id)" class="record event-card"><InvitationCard :busy="responding" :invitation="item" @respond="respond(item, $event)"/></li></ul>
        <Pager :page="invitations.page" :total-pages="invitations.totalPages" @change="invitationPageTo" />
      </section>
      <div v-if="value.page.items.length && remaining && unreadCount !== 0 && !marking" class="actions">
        <button type="button" @click="seen(true)">{{ t('markAllRead') }}</button>
      </div>
      <p v-if="readError" role="alert">{{ readError.message }} <button type="button" :disabled="marking" @click="seen(readError.all)">{{ t('tryAgain') }}</button></p>
      <ul v-if="value.page.items.length" class="record-list clean-list">
        <li v-for="item in value.page.items" :key="String(item.id)" class="record event-card" :class="{ 'is-new': !item.isSeen }">
          <span v-if="!item.isSeen" class="new-notice">{{ t('newNotice') }}</span>
          <InvitationCard v-if="item.pendingInvitation" :busy="responding" :invitation="item.pendingInvitation" @respond="respond(item.pendingInvitation!, $event)" />
          <template v-else>
            <EventSentence :item="item" />
            <small><time :datetime="item.createdAt">{{ instanceTime(item.createdAtLocal) }}</time></small>
          </template>
        </li>
      </ul>
    </template>
    <button v-if="value?.mode === 'notifications' && filter === 'unseen' && remaining && !marking && !readError" type="button" class="next-unread" @click="reload()">{{ t('nextUnread') }}</button>
    <Pager v-if="value && (isFeed || filter === 'all')" :page="value.page.page" :total-pages="value.page.totalPages" @change="query.toPage" />
  </LoadState>
</template>

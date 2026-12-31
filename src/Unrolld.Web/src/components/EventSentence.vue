<script setup lang="ts">
import { computed } from 'vue'
import type { EventContext, FeedEvent, Invitation, Notification } from '../api/model.ts'
import { eventKey, t } from '../i18n/index.ts'
import { encodeId } from '../state.ts'
import { recapUrl, recapYear } from '../recaps.ts'
import GameName from './GameName.vue'
import UserLink from './UserLink.vue'

const props = defineProps<{ item: FeedEvent | Notification | Invitation }>()
const event = computed(() => {
  const item = props.item
  if ('senderUserId' in item) return {
    key: 'notificationKinds.InvitationReceived', context: item,
    actor: item.senderUsername ? { id: item.senderUserId, userName: item.senderUsername, profilePictureId: item.senderProfilePictureId } : undefined,
  }
  if ('userId' in item) return {
    key: eventKey('feedKinds', item.kind), context: item.context, actor: { ...item, id: item.userId },
  }
  return {
    key: eventKey('notificationKinds', item.kind), context: { ...item.context, campaignName: item.campaignName, gameLogoId: item.gameLogoId },
    actor: item.actor, target: item.participant ?? item.newMaster,
  }
})
const context = computed<EventContext>(() => event.value.context)
const year = computed(() => recapYear(context.value.year))
</script>

<template>
  <i18n-t v-if="event.key" :keypath="event.key" tag="p" class="event-sentence" scope="global">
    <template #actor><UserLink v-if="event.actor" :user="event.actor" /><template v-else>{{ t('someone') }}</template></template>
    <template #target><UserLink v-if="event.target" :user="event.target" /><template v-else>{{ t('kind' in item && item.kind === 'CampaignMasterChanged' ? 'anotherMember' : 'aMember') }}</template></template>
    <template #campaign>
      <RouterLink v-if="context.campaignId && context.campaignName" :to="`/campaigns/${encodeId(context.campaignId)}/sessions`"><GameName :name="context.campaignName" :logo="context.gameLogoId" /></RouterLink>
      <template v-else>{{ t('unavailable') }}</template>
    </template>
    <template #game>
      <RouterLink v-if="context.gameId && context.gameName" :to="`/games/${encodeId(context.gameId)}`"><GameName :name="context.gameName" :logo="context.gameLogoId" /></RouterLink>
    </template>
    <template #review>
      <RouterLink v-if="context.gameId && context.reviewId && event.actor" :to="{ path: `/games/${encodeId(context.gameId)}/reviews/${encodeId(context.reviewId)}`, query: { authorId: encodeId(event.actor.id) } }">{{ t('reviewLink') }}</RouterLink>
    </template>
    <template #session>
      <RouterLink v-if="context.campaignId && context.campaignName && context.sessionId" :to="`/campaigns/${encodeId(context.campaignId)}/sessions/${encodeId(context.sessionId)}`">{{ t('sessionLink') }}</RouterLink>
      <template v-else>{{ t('sessionLink') }}</template>
    </template>
    <template #recap>
      <RouterLink v-if="year" :to="{ path: recapUrl(year), query: { source: 'notifications' } }">{{ t('recapIssue', { year }) }}</RouterLink>
      <template v-else>{{ t('recapUnavailable') }}</template>
    </template>
  </i18n-t>
  <template v-else-if="'title' in item"><h2>{{ item.title }}</h2><p>{{ item.description }}</p></template>
  <p v-else>{{ t('userActivity') }}</p>
</template>

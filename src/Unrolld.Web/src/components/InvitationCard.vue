<script setup lang="ts">
import { t } from '../i18n/index.ts'
import type { Invitation } from '../api/model.ts'
import { instanceTime, label } from '../state.ts'
import EventSentence from './EventSentence.vue'

defineProps<{ invitation: Invitation; busy: boolean }>()
const emit = defineEmits<{ respond: [decision: 'accept' | 'decline'] }>()
</script>

<template>
  <div class="identity-text">
    <EventSentence :item="invitation" />
    <small><time :datetime="invitation.createdAt">{{ instanceTime(invitation.createdAtLocal) }}</time> · {{ label(invitation.campaignStatus) }}</small>
    <div class="actions invitation-actions task-actions">
      <button type="button" :disabled="busy || invitation.campaignStatus === 'Ended'" @click="emit('respond', 'accept')">{{ t('accept') }}</button>
      <button type="button" :disabled="busy" @click="emit('respond', 'decline')">{{ t('decline') }}</button>
    </div>
  </div>
</template>

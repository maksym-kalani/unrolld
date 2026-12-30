<script setup lang="ts">
import { t } from '../i18n/index.ts'
import type { Invitation } from '../api/model.ts'
import { dateTime, label } from '../state.ts'

defineProps<{ invitation: Invitation }>()
const emit = defineEmits<{ respond: [decision: 'accept' | 'decline'] }>()
</script>

<template>
  <div class="identity-text">
    <h2>{{ invitation.campaignName }}</h2>
    <small>{{ invitation.senderUsername ?? t('theSenderSProfileIsUnavailable') }} · {{ dateTime(invitation.createdAt) }} · {{ label(invitation.campaignStatus) }}</small>
    <div class="actions invitation-actions">
      <button type="button" :disabled="invitation.campaignStatus === 'Ended'" @click="emit('respond', 'accept')">{{ t('accept') }}</button>
      <button type="button" @click="emit('respond', 'decline')">{{ t('decline') }}</button>
    </div>
  </div>
</template>

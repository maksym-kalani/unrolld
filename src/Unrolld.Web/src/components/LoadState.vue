<script setup lang="ts">
import { computed } from 'vue'
import { t } from '../i18n/index.ts'
import { ApiError } from '../api/client.ts'

const props = defineProps<{ error?: unknown; loading?: boolean; empty?: boolean; emptyText?: string }>()
const emit = defineEmits<{ retry: [] }>()
const status = computed(() => props.error instanceof ApiError ? props.error.status : undefined)
const message = computed(() => {
  switch (status.value) {
    case 403: return [t('accessRestricted'), t('restrictedHint')]
    case 404: return [t('recordUnavailable'), t('missingHint')]
    case 0: return [t('couldNotConnectToUnrolld'), t('connectionHint')]
    default: return [t('couldNotLoadTheData'), t('loadHint')]
  }
})
</script>

<template>
  <div v-if="loading" class="empty" role="status">{{ t('loading') }}</div>
  <div v-else-if="error" class="load-error" role="alert">
    <svg viewBox="0 0 32 32" width="40" height="40" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true">
      <path d="M14 4a2.5 2.5 0 0 1 4 0l12 21a2.5 2.5 0 0 1-2 4H4a2.5 2.5 0 0 1-2-4zM16 12v7M16 24v.1" />
    </svg>
    <h2>{{ message[0] }}</h2>
    <p>{{ message[1] }}</p>
    <RouterLink v-if="status === 403 || status === 404" class="button primary" to="/feed">{{ t('backToFeed') }}</RouterLink>
    <button v-else class="primary" type="button" @click="emit('retry')">{{ t('tryAgain') }}</button>
  </div>
  <div v-else-if="empty" class="empty"><h2>{{ emptyText ?? t('noRecordsYet') }}</h2></div>
  <slot v-else />
</template>

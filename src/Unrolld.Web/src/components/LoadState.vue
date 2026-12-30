<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { ApiError } from '../api/client.ts'
import { errorText } from '../state.ts'
defineProps<{ error?: unknown; loading?: boolean; empty?: boolean; emptyText?: string }>()
const emit = defineEmits<{ retry: [] }>()
</script>

<template>
  <div v-if="loading" class="empty" role="status">{{ t('loading') }}</div>
  <div v-else-if="error" class="error-panel" role="alert">
    <h2>{{ error instanceof ApiError && error.status === 403 ? t('accessRestricted') : error instanceof ApiError && error.status === 404 ? t('recordUnavailable') : t('couldNotLoadTheData') }}</h2>
    <p>{{ errorText(error) }}</p>
    <button type="button" @click="emit('retry')">{{ t('tryAgain') }}</button>
  </div>
  <div v-else-if="empty" class="empty"><h2>{{ emptyText ?? t('noRecordsYet') }}</h2></div>
  <slot v-else />
</template>

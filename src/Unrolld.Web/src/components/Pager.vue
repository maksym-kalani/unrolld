<script setup lang="ts">
import { t } from '../i18n/index.ts'
const props = defineProps<{ page: number; totalPages: number }>()
const emit = defineEmits<{ change: [page: number] }>()
</script>

<template>
  <nav v-if="totalPages > 1" class="pager feed-pagination" :aria-label="t('resultPages')">
    <button type="button" :disabled="page <= 1" @click="emit('change', props.page - 1)">{{ t('previous') }}</button>
    <span>{{ t('page') }} {{ page }} {{ t('of') }} {{ totalPages }}</span>
    <button type="button" :disabled="page >= totalPages" @click="emit('change', props.page + 1)">{{ t('next') }}</button>
  </nav>
</template>

<script setup lang="ts">
import { ApiError } from '../api/client.ts'
import { errorText } from '../state.ts'
defineProps<{ error?: unknown; loading?: boolean; empty?: boolean; emptyText?: string }>()
const emit = defineEmits<{ retry: [] }>()
</script>

<template>
  <div v-if="loading" class="empty" role="status">Завантаження…</div>
  <div v-else-if="error" class="error-panel" role="alert">
    <h2>{{ error instanceof ApiError && error.status === 403 ? 'Доступ обмежено' : error instanceof ApiError && error.status === 404 ? 'Запис недоступний' : 'Дані не завантажено' }}</h2>
    <p>{{ errorText(error) }}</p>
    <button type="button" @click="emit('retry')">Спробувати ще раз</button>
  </div>
  <div v-else-if="empty" class="empty"><h2>{{ emptyText ?? 'Записів ще немає' }}</h2></div>
  <slot v-else />
</template>

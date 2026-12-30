<script setup lang="ts">
const props = defineProps<{ page: number; totalPages: number }>()
const emit = defineEmits<{ change: [page: number] }>()
</script>

<template>
  <nav v-if="totalPages > 1" class="pager feed-pagination" aria-label="Сторінки результатів">
    <button type="button" :disabled="page <= 1" @click="emit('change', props.page - 1)">Назад</button>
    <span>Сторінка {{ page }} з {{ totalPages }}</span>
    <button type="button" :disabled="page >= totalPages" @click="emit('change', props.page + 1)">Далі</button>
  </nav>
</template>

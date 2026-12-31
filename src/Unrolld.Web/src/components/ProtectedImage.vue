<script setup lang="ts">
import { onScopeDispose, ref, watch } from 'vue'
import { client, identity } from '../session.ts'
import { encodeId } from '../state.ts'
import type { Id } from '../api/client.ts'

const props = defineProps<{ file?: Id | null; alt?: string; fallback?: string; variant?: string; version?: number }>()
const image = ref('')
let request: AbortController | undefined
function clear() {
  request?.abort()
  if (image.value) URL.revokeObjectURL(image.value)
  image.value = ''
}
watch(() => [props.file, props.version, identity.value], async (_, previous) => {
  clear()
  if (props.file == null) return
  const operation = new AbortController()
  request = operation
  try {
    const blob = await client.request<Blob>(`/api/files/${encodeId(props.file)}`, { binary: true, signal: operation.signal, cache: previous && props.version !== previous[1] ? 'reload' : 'default' })
    if (!operation.signal.aborted && ['image/png', 'image/jpeg', 'image/webp'].includes(blob.type)) image.value = URL.createObjectURL(blob)
  } catch { if (!operation.signal.aborted) image.value = '' }
}, { immediate: true })
onScopeDispose(clear)
</script>

<template>
  <span class="protected-media" :class="[variant, { 'media-ready': image }]">
    <img v-if="image" :src="image" :alt="alt ?? ''" decoding="async" @error="clear">
    <span v-else class="media-fallback" aria-hidden="true">{{ fallback ?? '◇' }}</span>
  </span>
</template>

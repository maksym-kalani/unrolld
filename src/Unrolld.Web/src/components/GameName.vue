<script setup lang="ts">
import type { Id } from '../api/client.ts'
import ProtectedImage from './ProtectedImage.vue'

defineProps<{ name: string; logo?: Id | null; version?: number }>()
</script>

<template>
  <span class="game-name"><ProtectedImage v-if="logo" :file="logo" :version="version" variant="game-logo" />{{ name }}</span>
</template>

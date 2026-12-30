<script setup lang="ts">
import type { User } from '../api/model.ts'
import { encodeId } from '../state.ts'
import ProtectedImage from './ProtectedImage.vue'

defineProps<{ user: User }>()
</script>

<template>
  <RouterLink class="identity" :to="`/users/${encodeId(user.id)}`">
    <ProtectedImage :file="user.profilePictureId" variant="avatar" :fallback="user.userName.slice(0, 1)" />{{ user.userName }}
  </RouterLink>
</template>

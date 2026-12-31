<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed } from 'vue'
import { useRoute } from 'vue-router'

const route = useRoute()
const tabs = computed(() => [
  ['/staff/users', t('accounts')],
  ['/staff/bans', t('restrictions')],
  ['/staff/catalog', t('catalogManagement')],
] as const)
</script>

<template>
  <nav class="local-tabs" :aria-label="t('administrationSections')">
    <RouterLink v-for="[path, text] in tabs" :key="path" :to="path" :aria-current="route.path === path || route.path.startsWith(path + '/') ? 'page' : undefined">{{ text }}</RouterLink>
  </nav>
</template>

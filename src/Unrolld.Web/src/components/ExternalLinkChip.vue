<script setup lang="ts">
defineProps<{ href?: string }>()
</script>

<template>
  <component :is="href ? 'a' : 'span'" class="external-link-chip" :href="href" :target="href ? '_blank' : undefined" :rel="href ? 'noopener noreferrer' : undefined">
    <svg aria-hidden="true" focusable="false" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M10 13.5a3.5 3.5 0 0 0 5 0l4-4a3.5 3.5 0 0 0-5-5l-2 2M14 10.5a3.5 3.5 0 0 0-5 0l-4 4a3.5 3.5 0 0 0 5 5l2-2"/></svg>
    <span><slot /></span>
  </component>
</template>

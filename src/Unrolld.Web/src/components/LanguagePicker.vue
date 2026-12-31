<script setup lang="ts">
import { languages, locale, setLanguage, t } from '../i18n/index.ts'
</script>

<template>
  <label class="language-picker">
    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
      <circle cx="12" cy="12" r="10"/><ellipse cx="12" cy="12" rx="4.4" ry="10"/><path d="M2 12h20"/>
    </svg>
    <select id="app-language" :aria-label="t('language')" :value="locale" @change="setLanguage(($event.target as HTMLSelectElement).value)">
      <option v-for="language in languages" :key="language.code" :value="language.code" :lang="language.code">{{ language.name }}</option>
    </select>
  </label>
</template>

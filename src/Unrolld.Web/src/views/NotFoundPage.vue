<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { useRouter } from 'vue-router'
import { landing } from '../session.ts'
const router = useRouter()
</script>
<template><section class="page-heading"><h1>{{ t('pageNotFound') }}</h1><RouterLink :to="landing()">{{ t('goToHome') }}</RouterLink> <button type="button" @click="router.back()">{{ t('goBack') }}</button></section></template>

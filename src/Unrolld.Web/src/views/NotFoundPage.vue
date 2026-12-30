<script setup lang="ts">
import { useRouter } from 'vue-router'
import { landing } from '../session.ts'
const router = useRouter()
</script>
<template><section class="page-heading"><h1>Сторінку не знайдено</h1><RouterLink :to="landing()">На головну</RouterLink> <button type="button" @click="router.back()">Повернутися</button></section></template>

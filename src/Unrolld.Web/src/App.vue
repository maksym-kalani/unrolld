<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import type { Profile } from './api/model.ts'
import CommandDialog from './components/CommandDialog.vue'
import ProtectedImage from './components/ProtectedImage.vue'
import { locale, languages, setLanguage, t } from './i18n/index.ts'
import { client, identity, landing, notice, profilePictureVersion, staff, viewer } from './session.ts'
import { label, useLoad } from './state.ts'

interface InstallPrompt extends Event { prompt: () => Promise<unknown>; userChoice: Promise<{ outcome: string }> }
const route = useRoute()
const router = useRouter()
const menu = ref(false)
const focusTarget = ref<HTMLElement>()
const online = ref(navigator.onLine)
const available = ref<InstallPrompt>()
let countTimer: number | undefined
const links = computed(() => [
  ['/feed', t('feed')], ['/campaigns', t('myCampaigns')], ['/catalog', t('gameCatalog')], ['/users', t('users')],
  ['/notifications', t('notifications')], ...(staff() ? [['/staff', t('administration')]] : []),
])
const { value: avatar } = useLoad(async signal => {
  if (!viewer.value) return null
  const profile = await client.request<Profile>(`/api/users/${viewer.value.id}`, { signal })
  return profile.profilePictureId ?? null
}, () => `${identity.value}:${profilePictureVersion.value}`)
const { value: count, loading: loadingCount, reload: reloadCount } = useLoad(async signal => {
  if (!viewer.value) return null
  return (await client.request<{ count: number }>('/api/notifications/unseen-count', { signal })).count
}, () => String(identity.value))
const authPage = computed(() => route.meta.public === true)
const connectivity = () => { online.value = navigator.onLine }
const onInstallPrompt = (event: Event) => { event.preventDefault(); available.value = event as InstallPrompt }
const onInstalled = () => { available.value = undefined }
async function install() {
  const event = available.value
  if (!event) return
  available.value = undefined
  await event.prompt()
  await event.userChoice
}
function updateCount() {
  if (viewer.value) void reloadCount(true)
}
function pollCount() {
  if (!loadingCount.value && navigator.onLine && document.visibilityState === 'visible') updateCount()
}
onMounted(() => {
  countTimer = window.setInterval(pollCount, 60_000)
  document.addEventListener('visibilitychange', pollCount)
  window.addEventListener('online', connectivity)
  window.addEventListener('offline', connectivity)
  window.addEventListener('beforeinstallprompt', onInstallPrompt)
  window.addEventListener('appinstalled', onInstalled)
  window.addEventListener('unrolld-notifications-updated', updateCount)
})
onUnmounted(() => {
  window.clearInterval(countTimer)
  document.removeEventListener('visibilitychange', pollCount)
  window.removeEventListener('online', connectivity)
  window.removeEventListener('offline', connectivity)
  window.removeEventListener('beforeinstallprompt', onInstallPrompt)
  window.removeEventListener('appinstalled', onInstalled)
  window.removeEventListener('unrolld-notifications-updated', updateCount)
})
watch(identity, () => {
  if (!viewer.value && !route.meta.public) void router.replace('/login')
})
watch(() => route.path, async (path, previous) => {
  menu.value = false
  if (previous && previous !== '/' && path !== previous) {
    await nextTick()
    focusTarget.value?.focus({ preventScroll: true })
  }
})
</script>

<template>
  <a class="skip-link" href="#main-content" @click.prevent="focusTarget?.focus()">{{ t('skipToContent') }}</a>
  <div class="app-shell" :class="{ 'auth-mode': authPage }">
    <header v-if="!authPage && viewer" class="global-rail">
      <RouterLink class="wordmark" :to="landing()"><img src="/unrolld.svg" width="28" height="28" alt="">Unrolld</RouterLink>
      <button class="mobile-menu" type="button" :aria-expanded="menu" aria-controls="global-navigation" @click="menu = !menu">{{ t('navigation') }}</button>
      <nav id="global-navigation" :aria-label="t('mainNavigation')" :class="{ 'is-open': menu }">
        <RouterLink v-for="[path, text] in links" :key="path" :to="path" :aria-current="route.path === path || route.path.startsWith(path + '/') ? 'page' : undefined" :aria-label="path === '/notifications' && count ? `${text}, ${t('unreadNotifications', { p1: count })}` : undefined">
          {{ text }} <span v-if="path === '/notifications' && count" class="nav-count" aria-hidden="true">{{ count }}</span>
        </RouterLink>
      </nav>
      <div class="rail-identity"><RouterLink class="identity" to="/account" :aria-current="route.path === '/account' ? 'page' : undefined"><ProtectedImage :file="avatar" :version="profilePictureVersion" variant="avatar" :fallback="viewer.userName.slice(0, 1)"/><strong>{{ viewer.userName }}</strong></RouterLink><small>{{ viewer.roles.map(label).join(', ') }}</small></div>
    </header>
    <div class="page-column">
      <p v-if="notice" class="message" role="status">{{ notice }} <button type="button" @click="notice = ''">{{ t('close') }}</button></p>
      <p v-if="!online" class="message" role="status">{{ t('youAreOfflineTryAgainWhen') }}</p>
      <main id="main-content" ref="focusTarget" tabindex="-1">
        <RouterView v-slot="{ Component }"><component :is="Component" :key="identity" /></RouterView>
      </main>
      <footer class="product-footer"><span>Unrolld</span><div class="language-picker"><label for="app-language">{{ t('language') }}</label><select id="app-language" :value="locale" @change="setLanguage(($event.target as HTMLSelectElement).value)"><option v-for="language in languages" :key="language.code" :value="language.code" :lang="language.code">{{ language.name }}</option></select></div><button v-if="available" type="button" @click="install">{{ t('installUnrolld') }}</button></footer>
    </div>
  </div>
  <CommandDialog v-if="viewer" />
</template>

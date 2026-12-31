<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import type { Profile } from './api/model.ts'
import CommandDialog from './components/CommandDialog.vue'
import ProtectedImage from './components/ProtectedImage.vue'
import LanguagePicker from './components/LanguagePicker.vue'
import { t } from './i18n/index.ts'
import { rememberPage } from './router.ts'
import { admin, client, identity, landing, notice, profilePictureVersion, sessionExpired, staff, viewer } from './session.ts'
import { useLoad } from './state.ts'

interface InstallPrompt extends Event { prompt: () => Promise<unknown>; userChoice: Promise<{ outcome: string }> }
const route = useRoute()
const router = useRouter()
const menu = ref(false)
const menuToggle = ref<HTMLButtonElement>()
const focusTarget = ref<HTMLElement>()
const online = ref(navigator.onLine)
const available = ref<InstallPrompt>()
let countTimer: number | undefined
const links = computed(() => [
  ['/feed', t('feed')], ['/campaigns', t('myCampaigns')], ['/catalog', t('gameCatalog')], ['/users', t('users')],
  ['/notifications', t('notifications')], ...(staff() ? [['/staff', t('administration')]] : []),
])
const { value: avatar, reload: reloadAvatar } = useLoad(async signal => {
  if (!viewer.value) return null
  const profile = await client.request<Profile>(`/api/users/${viewer.value.id}`, { signal })
  return profile.profilePictureId ?? null
}, () => String(identity.value))
watch(profilePictureVersion, () => { void reloadAvatar(true) })
const { value: count, loading: loadingCount, reload: reloadCount } = useLoad(async signal => {
  if (!viewer.value) return null
  return (await client.request<{ count: number }>('/api/notifications/unseen-count', { signal })).count
}, () => String(identity.value))
const authPage = computed(() => route.meta.public === true)
const ownProfile = computed(() => `/users/${viewer.value?.id}`)
function currentNavPage(path: string) {
  if (path === '/users' && route.params.id === viewer.value?.id && !route.params.section) return undefined
  return route.path === path || route.path.startsWith(path + '/') ? 'page' : undefined
}
function closeMenu() {
  if (!menu.value) return
  menu.value = false
  menuToggle.value?.focus()
}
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
  if (viewer.value || route.meta.public) return
  if (sessionExpired.value) rememberPage(route)
  void router.replace('/login')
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
    <header v-if="!authPage && viewer" class="global-rail" @keydown.esc="closeMenu">
      <RouterLink class="wordmark" :to="landing()"><img src="/unrolld.svg" width="136" height="32" alt="Unrolld"></RouterLink>
      <button ref="menuToggle" class="mobile-menu" type="button" :aria-label="t('navigation')" :aria-expanded="menu" aria-controls="global-navigation" @click="menu = !menu">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M4 6h16M4 12h16M4 18h16"/></svg>
      </button>
      <nav id="global-navigation" :aria-label="t('mainNavigation')" :class="{ 'is-open': menu }">
        <RouterLink v-for="[path, text] in links" :key="path" :to="path" :aria-current="currentNavPage(path)" :aria-label="path === '/notifications' && count ? `${text}, ${t('unreadNotifications', { p1: count })}` : undefined" @click="route.path === path && closeMenu()">
          {{ text }} <span v-if="path === '/notifications' && count" class="nav-count" aria-hidden="true">{{ count }}</span>
        </RouterLink>
      </nav>
      <LanguagePicker class="rail-language" />
      <RouterLink class="identity rail-profile" :to="ownProfile" :aria-label="`${t('profile')}: ${viewer.userName}`" @click="menu = false">
        <ProtectedImage :file="avatar" :version="profilePictureVersion" variant="avatar" :fallback="viewer.userName.slice(0, 1)"/>
        <strong>{{ viewer.userName }}<svg v-if="staff()" class="role-mark" role="img" :aria-label="admin() ? t('administrator') : t('moderator')" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round">
          <title>{{ admin() ? t('administrator') : t('moderator') }}</title>
          <path v-if="admin()" d="M4 17 2 6l6 5 4-8 4 8 6-5-2 11H4Zm0 4h16"/>
          <path v-else d="M12 2 3 6v6q1 6 9 10 8-4 9-10V6L12 2Zm-4 9 3 3 5-6"/>
        </svg></strong>
      </RouterLink>
    </header>
    <div class="page-column">
      <p v-if="notice" class="message" role="status">{{ notice }} <button type="button" @click="notice = ''">{{ t('close') }}</button></p>
      <p v-if="!online" class="message" role="status">{{ t('youAreOfflineTryAgainWhen') }}</p>
      <main id="main-content" ref="focusTarget" tabindex="-1">
        <RouterView v-if="authPage || viewer || route.meta.notFound" v-slot="{ Component }"><component :is="Component" :key="identity" v-bind="route.path === '/notifications' ? { unreadCount: count } : {}" /></RouterView>
      </main>
      <footer v-if="authPage || available" class="product-footer"><LanguagePicker v-if="authPage" /><button v-if="available" type="button" @click="install">{{ t('installUnrolld') }}</button></footer>
    </div>
  </div>
  <CommandDialog v-if="viewer" />
</template>

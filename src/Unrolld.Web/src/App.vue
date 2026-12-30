<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import CommandDialog from './components/CommandDialog.vue'
import { client, identity, landing, notice, staff, viewer } from './session.ts'
import { label } from './state.ts'

interface InstallPrompt extends Event { prompt: () => Promise<unknown>; userChoice: Promise<{ outcome: string }> }
const route = useRoute()
const router = useRouter()
const menu = ref(false)
const focusTarget = ref<HTMLElement>()
const online = ref(navigator.onLine)
const available = ref<InstallPrompt>()
const count = ref<number>()
const links = computed(() => [
  ['/campaigns', 'Кампанії'], ['/catalog', 'Каталог ігор'], ['/users', 'Люди'], ['/feed', 'Стрічка'], ['/invitations', 'Запрошення'],
  ['/notifications', 'Сповіщення'], ['/account', 'Мій обліковий запис'],
  ...(staff() ? [['/staff/users', 'Облікові записи'], ['/staff/bans', 'Обмеження'], ['/staff/catalog', 'Керування каталогом']] : []),
])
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
  count.value = undefined
  if (!viewer.value) return
  void client.request<{ count: number }>('/api/notifications/unseen-count').then(value => { count.value = value.count }).catch(() => undefined)
}
onMounted(() => {
  window.addEventListener('online', connectivity)
  window.addEventListener('offline', connectivity)
  window.addEventListener('beforeinstallprompt', onInstallPrompt)
  window.addEventListener('appinstalled', onInstalled)
  window.addEventListener('unrolld-notifications-updated', updateCount)
})
onUnmounted(() => {
  window.removeEventListener('online', connectivity)
  window.removeEventListener('offline', connectivity)
  window.removeEventListener('beforeinstallprompt', onInstallPrompt)
  window.removeEventListener('appinstalled', onInstalled)
  window.removeEventListener('unrolld-notifications-updated', updateCount)
})
watch(identity, () => {
  updateCount()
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
  <a class="skip-link" href="#main-content" @click.prevent="focusTarget?.focus()">До вмісту</a>
  <div class="app-shell" :class="{ 'auth-mode': authPage }">
    <header v-if="!authPage && viewer" class="global-rail">
      <RouterLink class="wordmark" :to="landing()"><img src="/unrolld.svg" width="28" height="28" alt="">Unrolld</RouterLink>
      <button class="mobile-menu" type="button" :aria-expanded="menu" aria-controls="global-navigation" @click="menu = !menu">Навігація</button>
      <nav id="global-navigation" aria-label="Основна навігація" :class="{ 'is-open': menu }">
        <RouterLink v-for="[path, text] in links" :key="path" :to="path" :aria-current="route.path === path || route.path.startsWith(path + '/') ? 'page' : undefined">
          {{ text }} <span v-if="path === '/notifications' && count" class="nav-count" :aria-label="`${count} непрочитаних`">{{ count }}</span>
        </RouterLink>
      </nav>
      <div class="rail-identity"><strong>{{ viewer.userName }}</strong><small>{{ viewer.roles.map(label).join(', ') }}</small></div>
    </header>
    <div class="page-column">
      <p v-if="notice" class="message" role="status">{{ notice }} <button type="button" @click="notice = ''">Закрити</button></p>
      <p v-if="!online" class="message" role="status">Немає мережі. Після відновлення з’єднання можна повторити запит.</p>
      <main id="main-content" ref="focusTarget" tabindex="-1">
        <RouterView v-slot="{ Component }"><component :is="Component" :key="identity" /></RouterView>
      </main>
      <footer class="product-footer"><span>Unrolld</span><button v-if="available" type="button" @click="install">Встановити Unrolld</button></footer>
    </div>
  </div>
  <CommandDialog v-if="viewer" />
</template>

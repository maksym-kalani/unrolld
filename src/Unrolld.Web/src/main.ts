import { createApp } from 'vue'
import App from './App.vue'
import { i18n, locale } from './i18n/index.ts'
import { router } from './router.ts'
import { restoreSession } from './session.ts'
import './style.css'

document.documentElement.lang = locale.value
void restoreSession().then(() => createApp(App).use(i18n).use(router).mount('#app'))

if (import.meta.env.PROD && 'serviceWorker' in navigator && isSecureContext) {
  void navigator.serviceWorker.register('/sw.js').catch(() => undefined)
}

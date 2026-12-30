import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { defaultLanguage, languages, languageStorageKey } from './src/i18n/languages.ts'

const offlineMessages = Object.fromEntries(languages.map(({ code, messages }) => [code, [messages.offlineTitle, messages.offlineBody, messages.tryAgain]]))

export default defineConfig({
  plugins: [vue(), {
    name: 'unrolld-offline-language',
    transformIndexHtml(html, context) {
      if (context.path !== '/offline.html') return
      const messages = JSON.stringify(offlineMessages).replace(/</g, '\\u003c')
      const logo = readFileSync(new URL('./public/unrolld.svg', import.meta.url), 'utf8')
      return { html: html.replace('{{Logo}}', logo), tags: [{ tag: 'script', injectTo: 'body', children: `
        const offlineMessages = ${messages};
        let language = ${JSON.stringify(defaultLanguage)};
        try {
          const saved = localStorage.getItem(${JSON.stringify(languageStorageKey)});
          if (Object.hasOwn(offlineMessages, saved)) language = saved;
        } catch {}
        const [title, body, retry] = offlineMessages[language];
        document.documentElement.lang = language;
        document.title = title + ' — Unrolld';
        document.getElementById('offline-title').textContent = title;
        document.getElementById('offline-body').textContent = body;
        document.getElementById('offline-retry').textContent = retry;
      ` }] }
    },
  }],
  build: { rollupOptions: { input: ['index.html', 'offline.html'].map(name => fileURLToPath(new URL(name, import.meta.url))) } },
  server: { proxy: { '/api': 'http://127.0.0.1:5080' } },
})

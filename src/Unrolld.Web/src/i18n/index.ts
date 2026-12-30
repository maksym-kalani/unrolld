import { createI18n } from 'vue-i18n'
import { defaultLanguage, languages, languageStorageKey, loadLanguage, resolveLanguage } from './languages.ts'
import type uk from './uk.ts'

export { languages }

type Message = Exclude<keyof typeof uk, 'notificationKinds' | 'feedKinds'>
const dates = {
  calendar: { dateStyle: 'long', timeZone: 'UTC' },
  timestamp: { dateStyle: 'medium', timeStyle: 'short', timeZone: 'UTC' },
} satisfies Record<string, Intl.DateTimeFormatOptions>

export const i18n = createI18n({
  legacy: false,
  locale: loadLanguage(),
  fallbackLocale: defaultLanguage,
  messages: Object.fromEntries(languages.map(language => [language.code, language.messages])),
  datetimeFormats: Object.fromEntries(languages.map(language => [language.code, dates])),
})
export const locale = i18n.global.locale
export const d = i18n.global.d
export const t = (key: Message, params: Record<string, unknown> = {}) => i18n.global.t(key, params)

export function setLanguage(value: unknown) {
  const language = resolveLanguage(value)
  locale.value = language
  if (typeof document !== 'undefined') document.documentElement.lang = language
  try { globalThis.localStorage?.setItem(languageStorageKey, language) } catch { }
}

export function eventKey(group: 'feedKinds' | 'notificationKinds', kind: string) {
  const key = `${group}.${kind}`
  return i18n.global.te(key) ? key : undefined
}

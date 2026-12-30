import en from './en.ts'
import uk from './uk.ts'

export const languages = [
  { code: 'uk', name: 'Українська', messages: uk },
  { code: 'en', name: 'English', messages: en },
] as const
export type Language = typeof languages[number]['code']
export const defaultLanguage: Language = 'uk'
export const languageStorageKey = 'unrolld-language'

export function resolveLanguage(value: unknown): Language {
  return languages.find(language => language.code === value)?.code ?? defaultLanguage
}

export function loadLanguage(): Language {
  try { return resolveLanguage(globalThis.localStorage?.getItem(languageStorageKey)) }
  catch { return defaultLanguage }
}

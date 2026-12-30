import assert from 'node:assert/strict'
import { test } from 'node:test'
import { d, locale, notificationText, setLanguage, t } from '../src/i18n/index.ts'
import { languages, languageStorageKey, loadLanguage } from '../src/i18n/languages.ts'
import type { Notification } from '../src/api/model.ts'

function keys(value: Record<string, unknown>): string[] {
  return Object.entries(value).flatMap(([key, item]) => typeof item === 'object' && item
    ? keys(item as Record<string, unknown>).map(child => `${key}.${child}`) : [key]).sort()
}

test('each language has the same translation keys', () => {
  for (const language of languages) assert.deepEqual(keys(language.messages), keys(languages[0].messages))
})

test('the language defaults to Ukrainian, survives a new load and changes text and dates', () => {
  const storage = new Map<string, string>()
  const oldStorage = Object.getOwnPropertyDescriptor(globalThis, 'localStorage')
  Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
    getItem: (key: string) => storage.get(key), setItem: (key: string, value: string) => storage.set(key, value),
  } })
  try {
    assert.equal(loadLanguage(), 'uk')
    const date = new Date('2025-07-10T12:00:00Z')
    setLanguage('uk')
    assert.equal(t('feed'), 'Стрічка')
    assert.match(d(date, 'calendar'), /липня/)
    setLanguage('en')
    assert.equal(locale.value, 'en')
    assert.equal(storage.get(languageStorageKey), 'en')
    assert.equal(loadLanguage(), 'en')
    assert.equal(t('requestFailed', { p1: 404 }), 'Request failed (404)')
    assert.match(d(date, 'calendar'), /July/)
    storage.set(languageStorageKey, 'unsupported')
    assert.equal(loadLanguage(), 'uk')
  } finally {
    setLanguage('uk')
    if (oldStorage) Object.defineProperty(globalThis, 'localStorage', oldStorage)
    else Reflect.deleteProperty(globalThis, 'localStorage')
  }
})

test('known notification text is localized and unknown kinds keep the server text', () => {
  const notice: Notification = { id: 1, title: 'Server title', description: 'Server text', kind: 'InvitationReceived', context: {}, createdAt: '', isSeen: false }
  assert.equal(notificationText(notice, 'title'), 'Запрошення до кампанії')
  assert.equal(notificationText({ ...notice, kind: 'FutureKind' }, 'description'), notice.description)
})

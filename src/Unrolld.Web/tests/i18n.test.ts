import assert from 'node:assert/strict'
import { test } from 'node:test'
import { d, eventKey, i18n, locale, setLanguage, t } from '../src/i18n/index.ts'
import { languages, languageStorageKey, loadLanguage } from '../src/i18n/languages.ts'
import { instanceTime } from '../src/state.ts'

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

test('feed and notification times keep the instance clock across local midnight', () => {
  assert.equal(instanceTime('2026-12-30T16:01:00+02:00'), '16:01 30.12.2026')
  assert.equal(instanceTime('2026-07-01T00:09:00+03:00'), '00:09 01.07.2026')
  assert.equal(instanceTime('2026-01-02T22:00:00-05:00'), '22:00 02.01.2026')
})

test('sentences distinguish participation from completion and allow unknown events to fall back', () => {
  const data = { actor: 'laufin', campaign: 'Туман' }
  const sentence = (group: 'feedKinds' | 'notificationKinds', kind: string) => i18n.global.t(eventKey(group, kind)!, data)
  assert.equal(sentence('feedKinds', 'CampaignJoined'), 'laufin приєднався до кампанії Туман.')
  assert.notEqual(sentence('feedKinds', 'CampaignCompleted'), sentence('notificationKinds', 'CampaignCompleted'))
  assert.equal(eventKey('notificationKinds', 'FutureKind'), undefined)
})

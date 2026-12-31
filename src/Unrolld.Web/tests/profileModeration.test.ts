import assert from 'node:assert/strict'
import { createRequire } from 'node:module'
import { readFile } from 'node:fs/promises'
import { test } from 'node:test'
import { compile } from '@vue/compiler-ssr'
import { parse } from 'vue/compiler-sfc'
import { createSSRApp, defineComponent, h } from 'vue'
import { renderToString } from 'vue/server-renderer'
import { locale, t } from '../src/i18n/index.ts'
import { dateTime, encodeId, label, safeExternal } from '../src/state.ts'
import { lower } from '../src/accountCommands.ts'
import { admin, staff, viewer } from '../src/session.ts'

const source = await readFile(new URL('../src/views/ProfilePage.vue', import.meta.url), 'utf8')
const template = parse(source).descriptor.template!.content
const ssrRender = new Function('require', compile(template).code)(createRequire(import.meta.url))
async function renderProfile(actor: string[], target = ['User'], own = false, section = 'profile') {
  viewer.value = { id: own ? '42' : '7', userName: 'Actor', roles: actor }
  const context = {
    t, dateTime, encodeId, label, safeExternal, section, own, editAvatar: own && section === 'profile',
    value: { profile: { id: 42, userName: 'Target', roles: target, createdAt: '2029-01-01T00:00:00Z', links: [], isFollowing: false } },
    loading: false, error: null, campaigns: null, campaignsLoading: false, campaignsError: null,
    back: '/users', busy: false, signoutPending: false, profilePictureVersion: 0,
    staff, admin, lower, follow: () => {}, changePassword: () => {}, signOut: () => {},
    userId: () => '42', tabLink: (tab: string) => `/users/42/${tab}`,
  }
  const app = createSSRApp(defineComponent({ setup: () => context, ssrRender }))
  app.component('LoadState', defineComponent({ inheritAttrs: false, setup: (_, { slots }) => () => slots.default?.() }))
  app.component('RouterLink', defineComponent({ props: ['to'], setup: (props, { slots }) => () => h('a', { href: typeof props.to === 'string' ? props.to : props.to.path }, slots.default?.()) }))
  for (const name of ['ProtectedImage', 'CatalogPage', 'GameName', 'Pager', 'ReviewCard', 'RecapList']) app.component(name, { render: () => null })
  return renderToString(app)
}

function moderation(html: string) {
  const group = html.match(/<section[^>]*aria-label="Moderation"[^>]*>(.*?)<\/section>/s)?.[1]
  assert.ok(group, 'the visible staff profile overview must have a labeled Moderation group')
  return group
}

locale.value = 'en'

test('Moderator sees history and restriction, not Admin actions, on another lower profile', async () => {
  const group = moderation(await renderProfile(['Moderator']))
  assert.match(group, /<h2>Moderation<\/h2>/)
  assert.match(group, /href="\/staff\/bans\?userId=42"/)
  assert.match(group, /Restrict access/)
  assert.doesNotMatch(group, /Add role|Edit links|Delete account|Lift restriction|Replace restriction/)
})

test('Admin can act on a Moderator and the delete trigger uses the brown primary style', async () => {
  const html = await renderProfile(['Admin'], ['Moderator'])
  const group = moderation(html)
  for (const action of ['Restrict access', 'Add role', 'Edit links', 'Delete account']) assert.ok(group.includes(action), action)
  assert.match(group, /<button[^>]*class="primary"[^>]*>Delete account<\/button>/)
  assert.match(html, /class="task-section account-actions"[^>]*aria-label="Moderation"/)
  assert.match(html, />Follow<\/button>/)
  for (const tab of ['statistics', 'reviews', 'favorites', 'wishlist']) assert.ok(html.includes(`/users/42/${tab}`))
})

test('equal or higher roles do not offer restriction and an Admin target cannot be deleted', async () => {
  const admin = moderation(await renderProfile(['Admin'], ['User', 'Admin']))
  assert.match(admin, /Add role/)
  assert.match(admin, /Edit links/)
  assert.doesNotMatch(admin, /Restrict access|Delete account/)
  assert.doesNotMatch(moderation(await renderProfile(['Admin'], [])), /Delete account/)
  for (const target of [['Moderator'], ['Admin']]) {
    const group = moderation(await renderProfile(['Moderator'], target))
    assert.doesNotMatch(group, /Restrict access|Add role|Edit links|Delete account/)
  }
})

test('self keeps the owner editor but has no staff write controls', async () => {
  for (const actor of [['Admin'], ['Moderator']]) {
    const html = await renderProfile(actor, actor, true)
    assert.match(html, /aria-label="Account"/)
    assert.match(html, /<button[^>]*class="profile-links-edit"[^>]*aria-label="Add link"[^>]*>/)
    assert.doesNotMatch(moderation(html), /Restrict access|Add role|Edit links|Delete account/)
  }
})

test('ordinary users and non-overview tabs have no moderation group', async () => {
  for (const actor of [['User'], []]) {
    for (const own of [false, true]) assert.doesNotMatch(await renderProfile(actor, ['User'], own), /aria-label="Moderation"/)
  }
  assert.doesNotMatch(await renderProfile(['Admin'], ['User'], false, 'favorites'), /aria-label="Moderation"/)
})

test('the moderation heading is localized in Ukrainian', async () => {
  locale.value = 'uk'
  try {
    const html = await renderProfile(['Moderator'])
    assert.match(html, /aria-label="Модерація"/)
    assert.match(html, /<h2>Модерація<\/h2>/)
  } finally { locale.value = 'en' }
})

import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'
import { parse } from '@vue/compiler-sfc'
import { compile, createSSRApp, defineComponent, h } from 'vue'
import { renderToString } from 'vue/server-renderer'
import { t } from '../src/i18n/index.ts'
import { dateTime, encodeId, label, safeExternal, same } from '../src/state.ts'

async function render(view: string, data: Record<string, unknown>) {
  const source = readFileSync(new URL(`../src/views/${view}.vue`, import.meta.url), 'utf8')
  const template = parse(source).descriptor.template!.content
  const app = createSSRApp(defineComponent({ render: compile(template), setup: () => ({ t, dateTime, encodeId, label, safeExternal, same, apply: () => {}, addGame: () => {}, follow: () => {}, changePassword: () => {}, signOut: () => {}, profilePictureVersion: 0, ...data }) }))
  app.component('LoadState', defineComponent({ inheritAttrs: false, setup: (_, { slots }) => () => slots.default?.() }))
  app.component('RouterLink', defineComponent({ setup: (_, { slots }) => () => h('a', slots.default?.()) }))
  for (const name of ['StaffTabs', 'ProtectedImage', 'GameName', 'CatalogPage', 'ReviewCard', 'RecapList', 'Pager']) {
    app.component(name, defineComponent({ render: () => null }))
  }
  return renderToString(app)
}

const query = { read: () => '', route: { params: {}, path: '/catalog', fullPath: '/catalog' } }

test('catalog and both staff lists keep filters and sorting in independent closed disclosures', async () => {
  for (const [view, data] of [
    ['CatalogPage', { manage: false, collection: undefined, name: '', tags: '', state: 'Active', sort: 'Name', direction: 'Asc', uploading: false }],
    ['CatalogPage', { manage: false, collection: 'favorites', name: '', tags: '', state: 'Active', sort: 'AddedAt', direction: 'Desc', uploading: false }],
    ['CatalogPage', { manage: true, collection: undefined, name: '', tags: '', state: 'Deleted', sort: 'Name', direction: 'Asc', uploading: false }],
    ['StaffPage', { userId: undefined, isBans: false, form: {}, roles: ['Admin', 'Moderator', 'User'] }],
    ['StaffPage', { userId: undefined, isBans: true, form: {}, roles: [] }],
  ] as const) {
    const html = await render(view, { query, value: null, loading: false, error: null, ...data })
    const panels = [...html.matchAll(/<details\b([^>]*)>([\s\S]*?)<\/details>/g)]
    assert.equal(panels.length, 2, `${view}: two disclosures`)
    assert.ok(panels.every(panel => !/\bopen(?:\s|=|$)/.test(panel[1])), `${view}: initially closed`)
    assert.ok(panels.every(panel => !/\bname=/.test(panel[1])), `${view}: independent`)
    assert.match(panels[0][2], /<summary[^>]*>[^<]+<\/summary>/)
    assert.match(panels[0][2], /<(input|select)\b/)
    assert.doesNotMatch(panels[0][2], /<option value="Asc">/)
    assert.match(panels[1][2], /<option value="Asc">/)
    assert.match(panels[1][2], /<option value="Desc">/)
    assert.match(html.replace(/<details\b[\s\S]*?<\/details>/g, ''), /<button[^>]*type="submit"[^>]*>/)
  }
})

test('profiles retain every saved link and put the owner pencil action after the list', async () => {
  const links = [
    { label: 'Journal', url: 'https://example.org/' },
    { label: 'Archive', url: 'ftp://example.org/book' },
    { label: 'Incomplete', url: 'https://' },
    { label: 'Untrusted', url: 'javascript:alert(1)' },
  ]
  for (const own of [false, true]) {
    const html = await render('ProfilePage', {
      query, value: { profile: { id: 1, userName: 'Reader', roles: ['User'], links, createdAt: '', profilePictureId: null } },
      section: 'profile', back: '/users', own, editAvatar: false, campaigns: null, campaignsLoading: false, campaignsError: null,
      loading: false, error: null, busy: false, signoutPending: false,
      tabLink: () => '/users/1',
    })
    const area = [...html.matchAll(/<section\b[^>]*>([\s\S]*?)<\/section>/g)].find(section => section[1].includes(`<h2>${t('links')}</h2>`))?.[1]
    assert.ok(area, 'dedicated Links heading')
    for (const link of links) assert.ok(area.includes(link.label), link.label)
    assert.match(area, /href="https:\/\/example.org\/"[^>]*target="_blank"[^>]*rel="noopener noreferrer"/)
    for (const url of ['ftp://example.org/book', 'https://', 'javascript:alert(1)']) {
      assert.ok(area.includes(url), `saved address remains visible: ${url}`)
      assert.ok(!area.includes(`href="${url}"`), `not navigable: ${url}`)
    }
    assert.equal((area.match(/<button\b/g) ?? []).length, own ? 1 : 0)
    const action = area.match(/<button\b([^>]*)>([\s\S]*?)<\/button>/)
    if (own) {
      assert.ok(action)
      assert.match(action[1], /class="profile-links-edit"/)
      assert.match(action[1], /type="button"/)
      assert.ok(action[2].includes(t('editLinks')))
      assert.match(action[2], /<svg[^>]*aria-hidden="true"[^>]*><path d="m4 16-1 5 5-1L20 8a2\.8 2\.8 0 0 0-4-4L4 16Zm9-9 4 4"/)
      assert.ok(area.indexOf('</ul>') < action.index!, 'action follows the whole list, including text-only links')
    }
  }
})

test('empty profiles put the owner add-link action after the empty text and omit it for other readers', async () => {
  for (const own of [false, true]) {
    const html = await render('ProfilePage', {
      query, value: { profile: { id: 1, userName: 'Reader', roles: [], links: [], createdAt: '' } },
      section: 'profile', back: '/users', own, editAvatar: false, campaigns: null,
      campaignsLoading: false, campaignsError: null, loading: false, error: null, busy: false, signoutPending: false, tabLink: () => '/users/1',
    })
    const area = html.match(/<section class="task-section profile-links">([\s\S]*?)<\/section>/)?.[1]
    assert.ok(area)
    assert.ok(area.includes(t('noLinksYet')))
    assert.doesNotMatch(area, /<ul\b/)
    assert.equal((area.match(/<button\b/g) ?? []).length, own ? 1 : 0)
    if (own) {
      assert.match(area, new RegExp(`<p[^>]*>${t('noLinksYet')}</p>[\\s\\S]*?<button[^>]*class="profile-links-edit"[^>]*>[\\s\\S]*?</svg> ${t('addLink')}</button>`))
    }
  }
})

const staffAccount = {
  query, userId: 2, isBans: false, back: '/staff/users', loading: false, error: null,
  value: { mode: 'user', record: { id: 2, userName: 'Reader', roles: ['User'], createdAt: '', isDeleted: false, isBanned: false } },
  viewer: { id: 1, roles: ['Admin'] }, admin: () => true, lower: () => true,
}

test('staff account task actions share the mobile layout for both button anchors and buttons', async () => {
  const html = await render('StaffPage', staffAccount)
  const actions = html.match(/<div class="actions task-actions">([\s\S]*?)<\/div>/)?.[1]
  assert.ok(actions, 'staff account actions opt into the shared mobile grid')
  assert.equal((actions.match(/<a\b[^>]*class="button"/g) ?? []).length, 2)
  assert.equal((actions.match(/<button\b/g) ?? []).length, 4)
  for (const key of ['restrictionHistory', 'openProfile', 'addRole', 'editLinks', 'restrictAccess', 'deleteAccount'] as const) {
    assert.ok(actions.includes(t(key)), key)
  }
})

test('only the eligible staff delete-account trigger uses the primary style', async () => {
  const html = await render('StaffPage', staffAccount)
  assert.match(html, new RegExp(`<button[^>]*class="primary"[^>]*>${t('deleteAccount')}</button>`))
  assert.equal((html.match(/class="primary"/g) ?? []).length, 1)
  for (const data of [
    { ...staffAccount, admin: () => false },
    { ...staffAccount, viewer: { id: 2, roles: ['Admin'] } },
    { ...staffAccount, value: { mode: 'user', record: { ...staffAccount.value.record, isDeleted: true } } },
  ]) {
    assert.ok(!(await render('StaffPage', data)).includes(t('deleteAccount')))
  }
})

import assert from 'node:assert/strict'
import { test } from 'node:test'
import { accountCommands, profileCompletion } from '../src/accountCommands.ts'
import { ApiError } from '../src/api/client.ts'
import { createWriteGate } from '../src/api/writeGate.ts'
import type { Profile } from '../src/api/model.ts'
import { action } from '../src/commands.ts'
import type { Command, Values } from '../src/commands.ts'
import { t } from '../src/i18n/index.ts'
import { client, identity, viewer } from '../src/session.ts'

const record: Profile = { id: 9007199254740993n, userName: 'Target', roles: ['User'], createdAt: '2029-01-01T00:00:00Z', links: [{ label: 'Site', url: 'https://example.test' }], favorites: [], wishlist: [], isFollowing: false }
const commands = accountCommands(() => ({}))
const path = (command: Command, values: Values = {}) => typeof command.path === 'string' ? command.path : command.path(values)

function profileScope() {
  viewer.value = { id: '7', userName: 'Admin', roles: ['Admin'] }
  identity.value++
  const route = { fullPath: `/users/${record.id}?from=/users`, params: { id: String(record.id) } }
  let current: Profile | undefined = record
  let reloads = 0
  let redirects = 0
  const scope = {
    route, profile: () => current,
    reload: async () => { reloads++; return true },
    leave: async () => { redirects++ },
  }
  return { scope, get reloads() { return reloads }, get redirects() { return redirects }, replace: (profile?: Profile) => { current = profile } }
}

test('shared grant and link forms preserve roles, target, validation and payloads', () => {
  commands.grant(record)
  const grant = action.value!
  assert.equal(grant.method, 'PUT')
  assert.equal(grant.title, t('grantQuestion', { p1: record.userName }))
  assert.equal(grant.cancel, t('keepRoles'))
  assert.equal(grant.description, t('grantEffect'))
  assert.deepEqual(grant.fields?.[0].options?.map(option => option.value), ['Admin', 'Moderator', 'User'])
  assert.equal(path(grant, { role: 'Moderator' }), `/api/users/${record.id}/roles/Moderator`)
  assert.throws(() => path(grant, { role: '../Admin' }), RangeError)
  commands.saveLinks(record)
  const links = action.value!
  assert.equal(links.method, 'PUT')
  assert.equal(path(links), `/api/users/${record.id}/links`)
  assert.equal(links.fields?.[0].max, 10)
  assert.deepEqual(links.fields?.[0].value, [{ name: 'Site', url: 'https://example.test' }])
  assert.deepEqual(links.body?.({ links: [{ name: 'New site', url: 'https://new.test' }] }), { links: [{ label: 'New site', url: 'https://new.test' }] })
})

test('restriction, replacement, lifting and deletion keep their existing confirmation and request contracts', () => {
  commands.ban(record)
  const ban = action.value!
  assert.equal(path(ban), '/api/bans')
  assert.equal(ban.method, 'POST')
  assert.equal(ban.title, t('banQuestion', { p1: record.userName }))
  assert.equal(ban.cancel, t('keepAccess'))
  assert.equal(ban.description, t('banEffect'))
  assert.deepEqual(ban.fields?.map(field => [field.name, field.required, field.max]), [['reason', true, 500], ['until', undefined, undefined]])
  assert.deepEqual(ban.body?.({ reason: 'Reason', until: '' }), { userId: record.id, reason: 'Reason', bannedUntil: null })
  assert.deepEqual(ban.body?.({ reason: 'Reason', until: '2029-01-02T18:00:00Z' }), { userId: record.id, reason: 'Reason', bannedUntil: '2029-01-02T18:00:00.000Z' })
  const restricted = { ...record, isBanned: true }
  commands.ban(restricted)
  assert.equal(action.value!.title, t('replaceBanQuestion', { p1: record.userName }))
  assert.equal(action.value!.description, t('replaceBanEffect'))
  commands.ban(restricted, true)
  const lift = action.value!
  assert.equal(path(lift), '/api/bans/unban')
  assert.equal(lift.title, t('liftQuestion', { p1: record.userName }))
  assert.equal(lift.description, t('liftEffect'))
  assert.equal(lift.cancel, t('keepRestriction'))
  assert.deepEqual(lift.body?.({ reason: '' }), { userId: record.id, unbanReason: null })
  assert.deepEqual(lift.body?.({ reason: 'Reason' }), { userId: record.id, unbanReason: 'Reason' })
  commands.remove(record)
  const remove = action.value!
  assert.equal(remove.method, 'DELETE')
  assert.equal(path(remove), `/api/users/${record.id}`)
  assert.equal(remove.title, t('deleteAccountQuestion', { p1: record.userName }))
  assert.equal(remove.cancel, t('keepAccount'))
  assert.equal(remove.description, t('deleteAccountEffect'))
})

test('Administration keeps the same refresh and reconciliation for every shared action', async () => {
  let reloads = 0
  const refresh = async () => { reloads++; return true }
  const staff = accountCommands(() => ({ refreshed: refresh, reconcile: refresh }))
  for (const open of [() => staff.grant(record), () => staff.saveLinks(record), () => staff.ban(record), () => staff.ban({ ...record, isBanned: true }), () => staff.ban({ ...record, isBanned: true }, true), () => staff.remove(record)]) {
    open()
    await action.value!.refreshed?.()
    assert.equal(await action.value!.reconcile?.(), true)
  }
  assert.equal(reloads, 12)
})

test('profile success reloads grant and links, but leaves Users after restriction or deletion', async () => {
  const fixture = profileScope()
  const profile = accountCommands((target, hidden) => profileCompletion(target, hidden, fixture.scope))
  for (const open of [() => profile.grant(record), () => profile.saveLinks(record), () => profile.ban(record), () => profile.remove(record)]) {
    open()
    await action.value!.refreshed?.()
  }
  assert.equal(fixture.reloads, 2)
  assert.equal(fixture.redirects, 2)
})

test('an uncertain hidden write only releases its gate for a confirmed profile result, never a network or access error', async context => {
  const fixture = profileScope()
  let failure = new ApiError(0)
  const read = context.mock.method(client, 'request', async (url: string, options?: { method?: string }) => {
    assert.equal(url, `/api/users/${record.id}`)
    assert.equal(options?.method ?? 'GET', 'GET')
    throw failure
  })
  const completion = profileCompletion(record, true, fixture.scope)
  const gate = createWriteGate()
  const key = 'POST /api/bans'
  gate.hold(key)
  for (const status of [0, 401, 403, 500]) {
    failure = new ApiError(status)
    assert.equal(await gate.reconcile(key, completion.reconcile!), false)
    assert.equal(gate.blocked(key), true)
    assert.equal(fixture.redirects, 0)
  }
  failure = new ApiError(404)
  assert.equal(await gate.reconcile(key, completion.reconcile!), true)
  assert.equal(gate.blocked(key), false)
  assert.equal(fixture.redirects, 1)
  assert.equal(fixture.reloads, 0)
  assert.equal(read.mock.callCount(), 5)
})

test('a still-visible uncertain target refreshes without redirect or automatic write', async context => {
  const fixture = profileScope()
  const read = context.mock.method(client, 'request', async () => record)
  assert.equal(await profileCompletion(record, true, fixture.scope).reconcile?.(), true)
  assert.equal(read.mock.callCount(), 1)
  assert.equal(fixture.reloads, 1)
  assert.equal(fixture.redirects, 0)
  read.mock.mockImplementation(async () => ({ ...record, id: 55 }))
  assert.equal(await profileCompletion(record, true, fixture.scope).reconcile?.(), false)
  assert.equal(fixture.reloads, 1)
})

test('completion does nothing for a changed identity, view or target, including a view reopened with fresh data', async context => {
  const read = context.mock.method(client, 'request', async () => record)
  for (const change of [
    (fixture: ReturnType<typeof profileScope>) => { identity.value++ },
    (fixture: ReturnType<typeof profileScope>) => { fixture.scope.route.fullPath = '/users/55' },
    (fixture: ReturnType<typeof profileScope>) => { fixture.scope.route.params.id = '55' },
    (fixture: ReturnType<typeof profileScope>) => { fixture.replace({ ...record }) },
    (fixture: ReturnType<typeof profileScope>) => { fixture.replace(undefined) },
  ]) {
    const fixture = profileScope()
    const completion = profileCompletion(record, true, fixture.scope)
    change(fixture)
    await completion.refreshed?.()
    assert.equal(await completion.reconcile?.(), false)
    assert.equal(fixture.reloads, 0)
    assert.equal(fixture.redirects, 0)
  }
  assert.equal(read.mock.callCount(), 0)
})

test('a late 404 cannot redirect after navigation or an identity change during the profile read', async context => {
  for (const changeIdentity of [false, true]) {
    const fixture = profileScope()
    const read = context.mock.method(client, 'request', async () => {
      if (changeIdentity) identity.value++
      else fixture.scope.route.fullPath = '/users/55'
      throw new ApiError(404)
    })
    assert.equal(await profileCompletion(record, true, fixture.scope).reconcile?.(), false)
    assert.equal(fixture.redirects, 0)
    read.mock.restore()
  }
})

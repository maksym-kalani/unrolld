import { ApiError, wireId } from './api/client.ts'
import type { Profile, StaffUser } from './api/model.ts'
import { openCommand, options } from './commands.ts'
import type { Command } from './commands.ts'
import { linkFields, readLinks } from './forms.ts'
import { t } from './i18n/index.ts'
import { client, identity, viewer } from './session.ts'
import { encodeId, label, same } from './state.ts'

type Account = Pick<StaffUser, 'id' | 'userName' | 'roles' | 'links'> & { isBanned?: boolean }
type Completion = Pick<Command, 'refreshed' | 'reconcile'>
export const accountRoles = ['Admin', 'Moderator', 'User']
const rank = (memberships: string[] = []) => memberships.includes('Admin') ? 3 : memberships.includes('Moderator') ? 2 : 1
export const lower = (record: Account) => !same(record.id, viewer.value?.id) && rank(record.roles) < rank(viewer.value?.roles)

export function accountCommands(complete: (record: Account, hidden: boolean) => Completion) {
  function saveLinks(record: Account) {
    openCommand({ title: t('editLinks'), submit: t('saveLinks'), method: 'PUT', path: `/api/users/${encodeId(record.id)}/links`, fields: linkFields((record.links ?? []).map(link => ({ name: link.label, url: link.url })), 10), body: values => ({ links: readLinks(values).map(item => ({ label: item.name, url: item.url })) }), ...complete(record, false) })
  }
  function grant(record: Account) {
    openCommand({ title: t('grantQuestion', { p1: record.userName }), submit: t('addRole'), cancel: t('keepRoles'), description: t('grantEffect'), method: 'PUT', path: values => {
      if (!accountRoles.includes(String(values.role))) throw new RangeError(t('selectARole'))
      return `/api/users/${encodeId(record.id)}/roles/${values.role}`
    }, fields: [{ name: 'role', label: t('role'), type: 'select', required: true, value: 'User', options: options(accountRoles, label) }], ...complete(record, false) })
  }
  function ban(record: Account, lift = false) {
    const title = t(lift ? 'liftQuestion' : record.isBanned ? 'replaceBanQuestion' : 'banQuestion', { p1: record.userName })
    openCommand({ title, submit: t(lift ? 'liftRestriction' : record.isBanned ? 'replaceRestriction' : 'restrictAccess'),
      description: t(lift ? 'liftEffect' : record.isBanned ? 'replaceBanEffect' : 'banEffect'), cancel: t(record.isBanned ? 'keepRestriction' : 'keepAccess'),
      method: 'POST', path: lift ? '/api/bans/unban' : '/api/bans',
      fields: lift ? [{ name: 'reason', label: t('reasonForLiftingTheRestriction'), type: 'textarea', max: 500 }] : [{ name: 'reason', label: t('reason'), type: 'textarea', required: true, max: 500 }, { name: 'until', label: t('expiresAtLocalTime'), type: 'datetime-local' }],
      body: values => lift ? { userId: wireId(record.id), unbanReason: values.reason || null } : { userId: wireId(record.id), reason: values.reason, bannedUntil: values.until ? new Date(String(values.until)).toISOString() : null }, ...complete(record, !lift),
    })
  }
  function remove(record: Account) {
    openCommand({ title: t('deleteAccountQuestion', { p1: record.userName }), submit: t('deleteAccount'), cancel: t('keepAccount'), description: t('deleteAccountEffect'), method: 'DELETE', path: `/api/users/${encodeId(record.id)}`, ...complete(record, true) })
  }
  return { saveLinks, grant, ban, remove }
}

export function profileCompletion(record: Account, hidden: boolean, scope: { profile: () => Profile | undefined; route: { fullPath: string; params: Record<string, unknown> }; reload: () => Promise<boolean>; leave: () => Promise<unknown> }): Completion {
  const target = encodeId(record.id)
  const epoch = identity.value
  const source = scope.route.fullPath
  const current = scope.profile()
  const active = () => epoch === identity.value && viewer.value !== null && scope.route.fullPath === source && same(scope.route.params.id, target) && scope.profile() === current && same(current?.id, target)
  return {
    refreshed: () => {
      if (!active()) return
      return hidden ? scope.leave() : scope.reload()
    },
    reconcile: async () => {
      if (!active()) return false
      if (!hidden) return scope.reload()
      try {
        const profile = await client.request<Profile>(`/api/users/${target}`)
        if (!active() || !same(profile.id, target)) return false
        return scope.reload()
      } catch (error) {
        if (!active() || !(error instanceof ApiError) || error.status !== 404) return false
        await scope.leave()
        return true
      }
    },
  }
}

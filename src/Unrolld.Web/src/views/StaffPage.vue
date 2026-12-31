<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, reactive, watch } from 'vue'
import { ApiError, apiPath, wireId } from '../api/client.ts'
import type { Ban, StaffUser } from '../api/model.ts'
import { openCommand, options } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import StaffTabs from '../components/StaffTabs.vue'
import { linkFields, readLinks } from '../forms.ts'
import { admin, client, viewer } from '../session.ts'
import { asId, dateTime, encodeId, label, same, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const isBans = computed(() => query.route.path === '/staff/bans')
const userId = computed(() => query.route.params.id ? asId(query.route.params.id) : undefined)
const form = reactive({ search: '', id: '', userId: '', bannedByUserId: '', role: '', isBanned: '', isDeleted: '', activeOnly: '', sortBy: '', sortDirection: '' })
const roles = ['Admin', 'Moderator', 'User']
watch(() => query.route.fullPath, () => Object.assign(form, query.filters(Object.keys(form))), { immediate: true })
const { value, error, loading, reload } = useLoad(async signal => {
  if (isBans.value) return { mode: 'bans' as const, page: await client.request<Page<Ban>>(query.list('/api/bans', query.filters(['userId','bannedByUserId','activeOnly','sortBy','sortDirection'])), { signal }) }
  if (!userId.value) return { mode: 'users' as const, page: await client.request<Page<StaffUser>>(query.list('/api/users/staff', query.filters(['search','id','role','isBanned','isDeleted','sortBy','sortDirection'])), { signal }) }
  for (const deleted of [false, true]) {
    const result = await client.request<Page<StaffUser>>(apiPath('/api/users/staff', { id: userId.value, isDeleted: deleted }), { signal })
    const record = result.items.find(item => same(item.id, userId.value))
    if (record) return { mode: 'user' as const, record }
  }
  throw new ApiError(404)
}, () => query.route.fullPath)
const back = computed(() => { const from = query.read('from'); return /^\/staff\/users(\?(?!.*[\\#\r\n]).*)?$/.test(from) ? from : '/staff/users' })
const rank = (memberships: string[] = []) => memberships.includes('Admin') ? 3 : memberships.includes('Moderator') ? 2 : 1
const lower = (record: StaffUser) => !same(record.id, viewer.value?.id) && rank(record.roles) < rank(viewer.value?.roles)
const refresh = () => reload(true)
function saveLinks(record: StaffUser) {
  openCommand({ title: t('editLinks'), submit: t('saveLinks'), method: 'PUT', path: `/api/users/${encodeId(record.id)}/links`, fields: linkFields((record.links ?? []).map(link => ({ name: link.label, url: link.url })), 10), body: values => ({ links: readLinks(values).map(item => ({ label: item.name, url: item.url })) }), refreshed: refresh, reconcile: refresh })
}
function grant(record: StaffUser) {
  openCommand({ title: t('grantQuestion', { p1: record.userName }), submit: t('addRole'), cancel: t('keepRoles'), description: t('grantEffect'), method: 'PUT', path: values => {
    if (!roles.includes(String(values.role))) throw new RangeError(t('selectARole'))
    return `/api/users/${encodeId(record.id)}/roles/${values.role}`
  }, fields: [{ name: 'role', label: t('role'), type: 'select', required: true, value: 'User', options: options(roles, label) }], refreshed: refresh, reconcile: refresh })
}
function ban(record: StaffUser, lift = false) {
  const title = t(lift ? 'liftQuestion' : record.isBanned ? 'replaceBanQuestion' : 'banQuestion', { p1: record.userName })
  openCommand({ title, submit: t(lift ? 'liftRestriction' : record.isBanned ? 'replaceRestriction' : 'restrictAccess'),
    description: t(lift ? 'liftEffect' : record.isBanned ? 'replaceBanEffect' : 'banEffect'), cancel: t(record.isBanned ? 'keepRestriction' : 'keepAccess'),
    method: 'POST', path: lift ? '/api/bans/unban' : '/api/bans',
    fields: lift ? [{ name: 'reason', label: t('reasonForLiftingTheRestriction'), type: 'textarea', max: 500 }] : [{ name: 'reason', label: t('reason'), type: 'textarea', required: true, max: 500 }, { name: 'until', label: t('expiresAtLocalTime'), type: 'datetime-local' }],
    body: values => lift ? { userId: wireId(record.id), unbanReason: values.reason || null } : { userId: wireId(record.id), reason: values.reason, bannedUntil: values.until ? new Date(String(values.until)).toISOString() : null }, refreshed: refresh, reconcile: refresh,
  })
}
function remove(record: StaffUser) {
  openCommand({ title: t('deleteAccountQuestion', { p1: record.userName }), submit: t('deleteAccount'), cancel: t('keepAccount'), description: t('deleteAccountEffect'), method: 'DELETE', path: `/api/users/${encodeId(record.id)}`, refreshed: refresh, reconcile: refresh })
}
function apply() {
  const keys = isBans.value ? ['userId','bannedByUserId','activeOnly','sortBy','sortDirection'] : ['search','id','role','isBanned','isDeleted','sortBy','sortDirection']
  return query.set(Object.fromEntries(keys.map(key => [key, form[key as keyof typeof form] || undefined])))
}
</script>

<template>
  <header class="page-heading"><nav v-if="userId" class="breadcrumb" :aria-label="t('breadcrumb')"><RouterLink :to="back">{{ t('accounts') }}</RouterLink></nav><h1>{{ isBans ? t('restrictionHistory') : value?.mode === 'user' ? value.record.userName : t('accounts') }}</h1></header>
  <StaffTabs />
  <form v-if="!userId" class="filter-bar list-controls" :aria-label="t('filters')" @submit.prevent="apply">
    <details>
      <summary>{{ t('filters') }}</summary>
      <div class="filter-fields">
        <template v-if="isBans"><label>{{ t('userId') }} <input v-model="form.userId" inputmode="numeric" pattern="[1-9][0-9]{0,18}"></label><label>{{ t('idOfUserWhoAppliedThe') }} <input v-model="form.bannedByUserId" inputmode="numeric" pattern="[1-9][0-9]{0,18}"></label><label>{{ t('status') }} <select v-model="form.activeOnly"><option value="">{{ t('all') }}</option><option value="true">{{ t('active2') }}</option></select></label></template>
        <template v-else><label>{{ t('nameOrEmail') }} <input v-model="form.search" type="search" maxlength="256"></label><label>ID <input v-model="form.id" inputmode="numeric" pattern="[1-9][0-9]{0,18}"></label><label>{{ t('role') }} <select v-model="form.role"><option value="">{{ t('all') }}</option><option v-for="role in roles" :key="role" :value="role">{{ label(role) }}</option></select></label><label>{{ t('status') }} <select v-model="form.isDeleted"><option value="">{{ t('notDeleted') }}</option><option value="true">{{ t('deleted') }}</option></select></label><label>{{ t('restrictions') }} <select v-model="form.isBanned"><option value="">{{ t('all') }}</option><option value="true">{{ t('restricted') }}</option><option value="false">{{ t('notRestricted') }}</option></select></label></template>
      </div>
    </details>
    <details>
      <summary>{{ t('sorting') }}</summary>
      <div class="filter-fields">
        <label>{{ t('sortBy') }} <select v-model="form.sortBy"><option value="">{{ t('default') }}</option><template v-if="isBans"><option value="BannedAt">{{ t('restrictionDate') }}</option></template><template v-else><option value="UserName">{{ t('name2') }}</option><option value="Email">{{ t('email') }}</option><option value="CreatedAt">{{ t('dateCreated') }}</option></template></select></label>
        <label>{{ t('order') }} <select v-model="form.sortDirection"><option value="">{{ t('default2') }}</option><option value="Asc">{{ t('ascending') }}</option><option value="Desc">{{ t('descending') }}</option></select></label>
      </div>
    </details>
    <button type="submit" class="primary">{{ t('apply') }}</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="value?.mode !== 'user' && !value?.page.items.length" :empty-text="t('noRecordsMatchTheseFilters')" @retry="reload()">
    <section v-if="value?.mode === 'user'" class="task-section"><h2>{{ t('account') }}</h2><dl class="facts"><dt>ID</dt><dd>{{ value.record.id }}</dd><template v-if="value.record.email"><dt>{{ t('emailAddress') }}</dt><dd>{{ value.record.email }}</dd></template><template v-if="value.record.roles"><dt>{{ t('roles') }}</dt><dd>{{ value.record.roles.map(label).join(', ') }}</dd></template><dt>{{ t('status') }}</dt><dd>{{ value.record.isDeleted ? t('deleted2') : value.record.isBanned ? t('accessRestricted') : t('active') }}</dd><dt>{{ t('created') }}</dt><dd>{{ dateTime(value.record.createdAt) }}</dd></dl>
      <ul v-if="value.record.links?.length" class="clean-list"><li v-for="(item,index) in value.record.links" :key="index">{{ item.label }}: {{ item.url }}</li></ul>
      <div class="actions task-actions"><RouterLink class="button" :to="`/staff/bans?userId=${encodeId(value.record.id)}`">{{ t('restrictionHistory') }}</RouterLink><RouterLink v-if="!value.record.isDeleted && !value.record.isBanned" class="button" :to="{ path: `/users/${encodeId(value.record.id)}`, query: { from: query.route.path } }">{{ t('openProfile') }}</RouterLink><button v-if="admin()" type="button" @click="grant(value.record)">{{ t('addRole') }}</button><button v-if="!value.record.isDeleted && (admin() || same(value.record.id, viewer?.id))" type="button" @click="saveLinks(value.record)">{{ t('editLinks') }}</button><button v-if="!value.record.isDeleted && lower(value.record)" type="button" @click="ban(value.record)">{{ value.record.isBanned ? t('replaceRestriction') : t('restrictAccess') }}</button><button v-if="!value.record.isDeleted && value.record.isBanned && lower(value.record)" type="button" @click="ban(value.record, true)">{{ t('liftRestriction') }}</button><button v-if="admin() && !value.record.isDeleted && !same(value.record.id, viewer?.id)" class="primary" type="button" @click="remove(value.record)">{{ t('deleteAccount') }}</button></div>
    </section>
    <ul v-else-if="value?.mode === 'users'" class="record-list clean-list"><li v-for="item in value.page.items" :key="String(item.id)" class="record">
      <div class="identity">
        <ProtectedImage :file="item.profilePictureId" variant="avatar" :fallback="item.userName.slice(0, 1)" />
        <div><h2><RouterLink :to="{ path: `/staff/users/${encodeId(item.id)}`, query: { from: query.route.fullPath } }">{{ item.userName }}</RouterLink></h2><small v-if="item.email">{{ item.email }}</small><small v-if="item.roles">{{ item.roles.map(label).join(', ') }}</small></div>
      </div><span v-if="item.isDeleted || item.isBanned" class="status">{{ item.isDeleted ? t('deleted2') : t('accessRestricted') }}</span></li></ul>
    <ul v-else-if="value?.mode === 'bans'" class="record-list clean-list"><li v-for="item in value.page.items" :key="String(item.id)" class="record"><div><h2><RouterLink :to="`/staff/users/${encodeId(item.userId)}`">{{ item.userEmail || t('user2', { p1: item.userId }) }}</RouterLink></h2><p>{{ item.reason }}</p><small>{{ dateTime(item.bannedAt) }}<template v-if="item.bannedByEmail"> — {{ item.bannedByEmail }}</template></small><small v-if="item.bannedUntil">{{ t('expiresAt') }} {{ dateTime(item.bannedUntil) }}</small><small v-if="item.unbannedAt">{{ t('lifted') }} {{ dateTime(item.unbannedAt) }}<template v-if="item.unbannedByEmail"> — {{ item.unbannedByEmail }}</template></small><p v-if="item.unbanReason">{{ item.unbanReason }}</p></div><span class="status">{{ item.isActive ? t('active3') : t('ended') }}</span></li></ul>
    <Pager v-if="value && value.mode !== 'user'" :page="value.page.page" :total-pages="value.page.totalPages" @change="query.toPage" />
  </LoadState>
</template>

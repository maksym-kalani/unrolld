<script setup lang="ts">
import { computed, reactive, watch } from 'vue'
import { ApiError, apiPath, wireId } from '../api/client.ts'
import type { Ban, StaffUser } from '../api/model.ts'
import { openCommand, options } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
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
  openCommand({ title: 'Редагувати посилання', submit: 'Зберегти посилання', method: 'PUT', path: `/api/users/${encodeId(record.id)}/links`, fields: linkFields((record.links ?? []).map(link => ({ name: link.label, url: link.url })), 10), body: values => ({ links: readLinks(values).map(item => ({ label: item.name, url: item.url })) }), refreshed: refresh, reconcile: refresh })
}
function grant(record: StaffUser) {
  openCommand({ title: 'Додати роль', submit: 'Додати роль', description: record.userName, method: 'PUT', path: values => {
    if (!roles.includes(String(values.role))) throw new RangeError('Оберіть роль.')
    return `/api/users/${encodeId(record.id)}/roles/${values.role}`
  }, fields: [{ name: 'role', label: 'Роль', type: 'select', required: true, value: 'User', options: options(roles, label) }], refreshed: refresh, reconcile: refresh })
}
function ban(record: StaffUser, lift = false) {
  const title = lift ? 'Зняти обмеження' : record.isBanned ? 'Замінити обмеження' : 'Обмежити доступ'
  openCommand({ title, submit: title, description: record.userName, method: 'POST', path: lift ? '/api/bans/unban' : '/api/bans',
    fields: lift ? [{ name: 'reason', label: 'Причина зняття', type: 'textarea', max: 500 }] : [{ name: 'reason', label: 'Причина', type: 'textarea', required: true, max: 500 }, { name: 'until', label: 'Діє до (місцевий час)', type: 'datetime-local' }],
    body: values => lift ? { userId: wireId(record.id), unbanReason: values.reason || null } : { userId: wireId(record.id), reason: values.reason, bannedUntil: values.until ? new Date(String(values.until)).toISOString() : null }, refreshed: refresh, reconcile: refresh,
  })
}
function remove(record: StaffUser) {
  openCommand({ title: 'Видалити обліковий запис', submit: 'Видалити обліковий запис', description: `Доступ ${record.userName} буде припинено. Відновлення облікового запису недоступне.`, method: 'DELETE', path: `/api/users/${encodeId(record.id)}`, refreshed: refresh, reconcile: refresh })
}
function apply() {
  const keys = isBans.value ? ['userId','bannedByUserId','activeOnly','sortBy','sortDirection'] : ['search','id','role','isBanned','isDeleted','sortBy','sortDirection']
  return query.set(Object.fromEntries(keys.map(key => [key, form[key as keyof typeof form] || undefined])))
}
</script>

<template>
  <header class="page-heading"><nav v-if="userId" class="breadcrumb" aria-label="Шлях"><RouterLink :to="back">Облікові записи</RouterLink></nav><h1>{{ isBans ? 'Історія обмежень' : value?.mode === 'user' ? value.record.userName : 'Облікові записи' }}</h1></header>
  <nav class="local-tabs" aria-label="Розділи керування"><RouterLink to="/staff/users" :aria-current="!isBans ? 'page' : undefined">Облікові записи</RouterLink><RouterLink to="/staff/bans" :aria-current="isBans ? 'page' : undefined">Обмеження</RouterLink><RouterLink to="/staff/catalog">Каталог</RouterLink></nav>
  <form v-if="!userId" class="filter-bar" aria-label="Фільтри" @submit.prevent="apply">
    <template v-if="isBans"><label>ID користувача <input v-model="form.userId" inputmode="numeric" pattern="[1-9][0-9]{0,18}"></label><label>ID автора обмеження <input v-model="form.bannedByUserId" inputmode="numeric" pattern="[1-9][0-9]{0,18}"></label><label>Стан <select v-model="form.activeOnly"><option value="">Усі</option><option value="true">Активні</option></select></label></template>
    <template v-else><label>Ім’я або пошта <input v-model="form.search" type="search" maxlength="256"></label><label>ID <input v-model="form.id" inputmode="numeric" pattern="[1-9][0-9]{0,18}"></label><label>Роль <select v-model="form.role"><option value="">Усі</option><option v-for="role in roles" :key="role" :value="role">{{ label(role) }}</option></select></label><label>Стан <select v-model="form.isDeleted"><option value="">Невидалені</option><option value="true">Видалені</option></select></label><label>Обмеження <select v-model="form.isBanned"><option value="">Усі</option><option value="true">З обмеженням</option><option value="false">Без обмеження</option></select></label></template>
    <label>Сортування <select v-model="form.sortBy"><option value="">Типове</option><template v-if="isBans"><option value="BannedAt">Дата обмеження</option></template><template v-else><option value="UserName">Ім’я</option><option value="Email">Пошта</option><option value="CreatedAt">Дата створення</option></template></select></label>
    <label>Порядок <select v-model="form.sortDirection"><option value="">Типовий</option><option value="Asc">За зростанням</option><option value="Desc">За спаданням</option></select></label><button type="submit">Застосувати</button>
  </form>
  <LoadState :loading="loading" :error="error" :empty="value?.mode !== 'user' && !value?.page.items.length" empty-text="За цими умовами записів немає" @retry="reload()">
    <section v-if="value?.mode === 'user'" class="task-section"><h2>Обліковий запис</h2><dl class="facts"><dt>ID</dt><dd>{{ value.record.id }}</dd><template v-if="value.record.email"><dt>Електронна пошта</dt><dd>{{ value.record.email }}</dd></template><template v-if="value.record.roles"><dt>Ролі</dt><dd>{{ value.record.roles.map(label).join(', ') }}</dd></template><dt>Стан</dt><dd>{{ value.record.isDeleted ? 'Видалено' : value.record.isBanned ? 'Доступ обмежено' : 'Активний' }}</dd><dt>Створено</dt><dd>{{ dateTime(value.record.createdAt) }}</dd></dl>
      <ul v-if="value.record.links?.length" class="clean-list"><li v-for="(item,index) in value.record.links" :key="index">{{ item.label }}: {{ item.url }}</li></ul>
      <div class="actions"><RouterLink class="button" :to="`/staff/bans?userId=${encodeId(value.record.id)}`">Історія обмежень</RouterLink><RouterLink v-if="!value.record.isDeleted && !value.record.isBanned" class="button" :to="{ path: `/users/${encodeId(value.record.id)}`, query: { from: query.route.path } }">Відкрити профіль</RouterLink><button v-if="admin()" type="button" @click="grant(value.record)">Додати роль</button><button v-if="!value.record.isDeleted && (admin() || same(value.record.id, viewer?.id))" type="button" @click="saveLinks(value.record)">Редагувати посилання</button><button v-if="!value.record.isDeleted && lower(value.record)" type="button" @click="ban(value.record)">{{ value.record.isBanned ? 'Замінити обмеження' : 'Обмежити доступ' }}</button><button v-if="!value.record.isDeleted && value.record.isBanned && lower(value.record)" type="button" @click="ban(value.record, true)">Зняти обмеження</button><button v-if="admin() && !value.record.isDeleted && !same(value.record.id, viewer?.id)" type="button" @click="remove(value.record)">Видалити обліковий запис</button></div>
    </section>
    <ul v-else-if="value?.mode === 'users'" class="record-list clean-list"><li v-for="item in value.page.items" :key="String(item.id)" class="record"><div><h2><RouterLink :to="{ path: `/staff/users/${encodeId(item.id)}`, query: { from: query.route.fullPath } }">{{ item.userName }}</RouterLink></h2><small v-if="item.email">{{ item.email }}</small><small v-if="item.roles">{{ item.roles.map(label).join(', ') }}</small></div><span v-if="item.isDeleted || item.isBanned" class="status">{{ item.isDeleted ? 'Видалено' : 'Доступ обмежено' }}</span></li></ul>
    <ul v-else-if="value?.mode === 'bans'" class="record-list clean-list"><li v-for="item in value.page.items" :key="String(item.id)" class="record"><div><h2><RouterLink :to="`/staff/users/${encodeId(item.userId)}`">{{ item.userEmail || `Користувач ${item.userId}` }}</RouterLink></h2><p>{{ item.reason }}</p><small>{{ dateTime(item.bannedAt) }}<template v-if="item.bannedByEmail"> — {{ item.bannedByEmail }}</template></small><small v-if="item.bannedUntil">Діє до {{ dateTime(item.bannedUntil) }}</small><small v-if="item.unbannedAt">Знято {{ dateTime(item.unbannedAt) }}<template v-if="item.unbannedByEmail"> — {{ item.unbannedByEmail }}</template></small><p v-if="item.unbanReason">{{ item.unbanReason }}</p></div><span class="status">{{ item.isActive ? 'Активне' : 'Завершено' }}</span></li></ul>
    <Pager v-if="value && value.mode !== 'user'" :page="value.page.page" :total-pages="value.page.totalPages" @change="query.toPage" />
  </LoadState>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { ApiError, apiPath, wireId } from '../api/client.ts'
import type { Id } from '../api/client.ts'
import type { Campaign, CampaignEvent, Character, GameDetail, Session, User } from '../api/model.ts'
import { openCommand, options } from '../commands.ts'
import type { Command, Field, Values } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { client, viewer } from '../session.ts'
import { asId, dateOnly, dateTime, encodeId, fileBody, label, same, useLoad, useQuery, weekdays } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const campaignId = () => asId(query.route.params.id)
const tab = computed(() => String(query.route.params.section ?? 'sessions'))
const member = (record: Campaign) => record.userIds.some(id => same(id, viewer.value?.id))
const manager = (record: Campaign) => member(record) && (same(record.creatorUserId, viewer.value?.id) || same(record.masterUserId, viewer.value?.id))
const writable = (record: Campaign) => record.status === 'Ongoing' || record.status === 'Paused'
const characterWriter = (record: Campaign) => writable(record) && member(record) && !same(record.masterUserId, viewer.value?.id)
const tabs = [['sessions', 'Сесії'], ['members', 'Учасники'], ['characters', 'Персонажі'], ['history', 'Історія'], ['about', 'Про кампанію'], ['manage', 'Керування']]
const path = () => `/api/campaigns/${campaignId()}`
const tabPath = (section: string) => `/campaigns/${campaignId()}/${section}`
const tabLink = (section: string) => ({ path: tabPath(section), query: { from: returnPath.value === '/campaigns' ? undefined : returnPath.value } })
const returnPath = computed(() => { const from = query.read('from'); return /^\/campaigns\?(?!.*[\\#\r\n])/.test(from) ? from : '/campaigns' })
const find = async <T extends { id: Id }>(address: string, wanted: string, signal: AbortSignal) => {
  let page = 1
  while (true) {
    const result = await client.request<Page<T>>(apiPath(address, { page, pageSize: 100 }), { signal })
    const record = result.items.find(item => same(item.id, wanted))
    if (record) return record
    if (page >= result.totalPages) throw new ApiError(404)
    page++
  }
}
async function users(ids: (Id | null | undefined)[], signal: AbortSignal) {
  const keys = [...new Set(ids.filter((value): value is Id => value != null).map(encodeId))]
  return Object.fromEntries(await Promise.all(keys.map(async id => {
    try { return [id, await client.request<User>(`/api/users/${id}`, { signal })] as const }
    catch (failure) { if (failure instanceof ApiError && [403, 404].includes(failure.status)) return [id, undefined] as const; throw failure }
  })))
}
const { value, error, loading, reload } = useLoad(async signal => {
  const result = await client.request<Page<Campaign>>(apiPath('/api/campaigns', { id: campaignId() }), { signal })
  const campaign = result.items.find(item => same(item.id, campaignId()))
  if (!campaign) throw new ApiError(404)
  let sessions: Page<Session> | undefined
  let session: Session | undefined
  let characters: Page<Character> | undefined
  let history: Page<CampaignEvent> | undefined
  let game: GameDetail | undefined
  let ids: (Id | null | undefined)[] = []
  if (tab.value === 'sessions') {
    if (query.route.params.item) {
      session = await find<Session>(`${path()}/sessions`, asId(query.route.params.item), signal)
      ids = [session.masterUserId, ...campaign.userIds, ...session.attendedUserIds, ...session.absentUserIds]
    } else sessions = await client.request<Page<Session>>(query.list(`${path()}/sessions`, { status: query.read('status') }), { signal })
  }
  if (tab.value === 'characters') {
    characters = await client.request<Page<Character>>(query.list(`${path()}/characters`), { signal })
    ids = characters.items.map(item => item.userId)
  }
  if (tab.value === 'history') {
    history = await client.request<Page<CampaignEvent>>(query.list(`${path()}/history`), { signal })
    ids = history.items.flatMap(item => [item.actorUserId, ...historyUsers(item).map(([, id]) => id)])
  }
  if (tab.value === 'members' || tab.value === 'about') ids = [...campaign.userIds, campaign.creatorUserId, campaign.masterUserId]
  if (tab.value === 'about') {
    try { game = await client.request<GameDetail>(`/api/games/${encodeId(campaign.gameId)}`, { signal }) }
    catch (failure) { if (!(failure instanceof ApiError) || failure.status !== 404) throw failure }
  }
  return { campaign, sessions, session, characters, history, game, users: await users(ids, signal) }
}, () => query.route.fullPath)
const name = (id?: Id | null) => id == null ? 'Не призначено' : value.value?.users[String(id)]?.userName ?? 'Профіль недоступний'
const command = (title: string, method: Command['method'], suffix: string, config: Partial<Command> = {}) => openCommand({ title, submit: title, method, path: path() + suffix, refreshed: () => reload(true), reconcile: () => reload(), ...config })
const days = (current?: string[]): Field => ({ name: 'weekdays', label: 'Дні обліку', type: 'multi', value: current ?? ['Monday'], options: options(weekdays, label) })
function schedule(campaign: Campaign, convert = false) {
  command(convert ? 'Перетворити на кампанію' : 'Змінити розклад', convert ? 'POST' : 'PUT', convert ? '/convert-to-recurring' : '/schedule', {
    description: convert ? 'Датована сесія збережеться. Недатована сесія буде вилучена.' : undefined,
    fields: [days(campaign.schedule?.weekdays), ...(!convert ? [{ name: 'trackingStartDate', label: 'Початок обліку', type: 'date' as const, value: campaign.schedule?.trackingStartDate }] : [])],
    body: values => {
      if (!Array.isArray(values.weekdays) || !values.weekdays.length) throw new RangeError('Оберіть дні обліку.')
      return { weekdays: values.weekdays, ...(values.trackingStartDate ? { trackingStartDate: values.trackingStartDate } : {}) }
    },
  })
}
function character(item?: Character) {
  command(item ? 'Редагувати персонажа' : 'Додати персонажа', item ? 'PUT' : 'POST', item ? `/characters/${encodeId(item.id)}` : '/characters', {
    fields: [{ name: 'name', label: 'Ім’я персонажа', value: item?.name, required: true, max: 200 }, { name: 'isActive', label: 'Активний персонаж', type: 'checkbox', value: item?.isActive ?? true }],
    body: values => ({ name: values.name, isActive: values.isActive }),
  })
}
function picture(item: Character) {
  command('Завантажити портрет', 'POST', `/characters/${encodeId(item.id)}/picture`, {
    fields: [{ name: 'file', label: 'Портрет', type: 'file', accept: 'image/jpeg,image/png,image/webp', required: true }],
    body: values => fileBody(values.file as File),
  })
}
function invite() {
  command('Запросити учасника', 'POST', '/invitations', {
    fields: [{ name: 'userId', label: 'ID користувача', required: true, max: 19 }],
    body: (values: Values) => ({ userId: wireId(String(values.userId)) }),
  })
}
const sessionPath = (item: Session, suffix = '') => `/sessions/${encodeId(item.id)}${suffix}`
function dateDialog(item: Session) {
  command(item.date ? 'Перенести сесію' : 'Призначити дату', 'PUT', sessionPath(item, '/date'), {
    fields: [{ name: 'date', label: 'Дата сесії', type: 'date', value: item.date, required: true }], body: fields => ({ date: fields.date }),
  })
}
const sessionMembers = (campaign: Campaign, session: Session) => [...new Set([...campaign.userIds, ...session.attendedUserIds, ...session.absentUserIds].map(encodeId))]
const historyNames: Record<string, string> = { CampaignCreated: 'Кампанію створено', CampaignPaused: 'Кампанію призупинено', CampaignResumed: 'Кампанію продовжено', CampaignReactivated: 'Кампанію відновлено', CampaignModeChanged: 'Формат змінено', CampaignCompleted: 'Кампанію завершено', CampaignMasterAssigned: 'Майстра призначено', CampaignMasterChanged: 'Майстра змінено', CampaignMasterAssignmentEnded: 'Повноваження майстра завершено', CampaignParticipantLeft: 'Учасник вийшов', CampaignParticipantRemoved: 'Учасника вилучено', CampaignParticipationStarted: 'Учасник приєднався', CampaignParticipationEnded: 'Участь завершено' }
function historyUsers(item: CampaignEvent): [string, Id][] {
  const names = { participantUserId: 'Учасник', masterUserId: 'Майстер', previousMasterUserId: 'Попередній майстер', newMasterUserId: 'Новий майстер' }
  return Object.entries(names).flatMap(([key, label]) => {
    const id = item.context[key]
    return typeof id === 'number' || typeof id === 'bigint' ? [[label, id] as [string, Id]] : []
  })
}
function historyDetails(item: CampaignEvent) {
  const ctx = item.context
  const details = historyUsers(item).map(([title, id]) => `${title}: ${name(id)}`)
  if (typeof ctx.previousStatus === 'string') details.push(`Попередній стан: ${label(ctx.previousStatus)}`)
  if (typeof ctx.newStatus === 'string') details.push(`Новий стан: ${label(ctx.newStatus)}`)
  if (typeof ctx.previousIsOneshot === 'boolean') details.push(`Попередній формат: ${ctx.previousIsOneshot ? 'ваншот' : 'кампанія'}`)
  const format = ctx.newIsOneshot ?? ctx.initialIsOneshot
  if (typeof format === 'boolean') details.push(`Формат: ${format ? 'ваншот' : 'кампанія'}`)
  return details
}
</script>

<template>
  <LoadState :error="error" :loading="loading" @retry="reload()">
    <template v-if="value">
      <header class="page-heading"><nav class="breadcrumb" aria-label="Шлях"><RouterLink :to="returnPath">Кампанії</RouterLink></nav><h1>{{ value.campaign.name }}</h1></header>
      <div class="campaign-context"><span>{{ value.campaign.isOneshot ? 'Ваншот' : 'Повторювана кампанія' }}</span><span>{{ label(value.campaign.status) }}</span></div>
      <nav class="local-tabs" aria-label="Розділи кампанії"><template v-for="[section, title] in tabs" :key="section"><RouterLink v-if="section !== 'manage' || manager(value.campaign)" :to="tabLink(section)" :aria-current="tab === section ? 'page' : undefined">{{ title }}</RouterLink></template></nav>
      <section v-if="tab === 'sessions'" class="task-section">
        <template v-if="value.session">
          <RouterLink :to="{ ...tabLink('sessions'), query: { ...tabLink('sessions').query, page: query.read('sessionPage') || undefined, status: query.read('sessionStatus') || undefined } }">Усі сесії</RouterLink>
          <div class="section-heading"><h2>{{ dateOnly(value.session.date) }}</h2><span>{{ label(value.session.status) }}</span></div>
          <p>Майстер сесії: {{ name(value.session.masterUserId) }}</p>
          <div v-if="writable(value.campaign) && member(value.campaign)" class="actions task-group">
            <button v-if="value.session.date || manager(value.campaign)" type="button" @click="dateDialog(value.session)">{{ value.session.date ? 'Перенести дату' : 'Призначити дату' }}</button>
            <template v-if="!value.campaign.isOneshot && value.session.date">
              <button v-if="value.session.isExplicitlyCancelled || value.session.status !== 'Cancelled'" type="button" @click="command(value.session.isExplicitlyCancelled ? 'Повернути сесію' : 'Скасувати сесію', value.session.isExplicitlyCancelled ? 'DELETE' : 'PUT', sessionPath(value.session, '/cancellation'))">{{ value.session.isExplicitlyCancelled ? 'Повернути сесію' : 'Скасувати сесію' }}</button>
              <button v-if="manager(value.campaign) && ['Held', 'Cancelled'].includes(value.session.status)" type="button" @click="command('Видалити минулу сесію', 'DELETE', sessionPath(value.session), { refreshed: () => { void query.router.push(tabLink('sessions')) } })">Видалити сесію</button>
            </template>
          </div>
          <div class="task-group"><h3>Відвідування</h3><ul class="record-list clean-list"><li v-for="id in sessionMembers(value.campaign, value.session)" :key="id" class="record">
            <div><RouterLink :to="`/users/${id}`">{{ name(wireId(id)) }}</RouterLink><small>{{ value.session.absentUserIds.some(item => same(item, id)) ? 'Відсутність позначено' : value.session.attendedUserIds.some(item => same(item, id)) ? 'Участь враховано' : 'Немає позначки' }}</small></div>
            <button v-if="writable(value.campaign) && member(value.campaign) && value.session.date" type="button" @click="command(value.session.absentUserIds.some(item => same(item, id)) ? 'Прибрати відсутність' : 'Позначити відсутність', value.session.absentUserIds.some(item => same(item, id)) ? 'DELETE' : 'PUT', sessionPath(value.session, `/absences/${id}`), { description: name(wireId(id)) })">{{ value.session.absentUserIds.some(item => same(item, id)) ? 'Прибрати відсутність' : 'Позначити відсутність' }}</button>
          </li></ul></div>
        </template>
        <template v-else>
          <div class="section-heading"><h2>Сесії</h2><label>Стан <select :value="query.read('status')" @change="query.set({ from: query.read('from') || undefined, status: ($event.target as HTMLSelectElement).value || undefined })"><option value="">Усі</option><option v-for="item in ['Planned','Held','Cancelled']" :key="item" :value="item">{{ label(item) }}</option></select></label></div>
          <div v-if="!value.sessions?.items.length" class="empty"><p>Сесій за цими умовами немає.</p></div>
          <ul v-else class="record-list clean-list"><li v-for="session in value.sessions.items" :key="String(session.id)" class="record"><h3><RouterLink :to="{ path: `${tabPath('sessions')}/${encodeId(session.id)}`, query: { from: query.read('from') || undefined, sessionPage: query.read('page') || undefined, sessionStatus: query.read('status') || undefined } }">{{ dateOnly(session.date) }}</RouterLink></h3><span class="status">{{ label(session.status) }}</span></li></ul>
          <Pager v-if="value.sessions" :page="value.sessions.page" :total-pages="value.sessions.totalPages" @change="query.toPage" />
        </template>
      </section>
      <section v-else-if="tab === 'members'" class="task-section">
        <div class="section-heading"><h2>Учасники</h2><button v-if="manager(value.campaign) && writable(value.campaign)" type="button" class="primary" @click="invite">Запросити учасника</button></div>
        <ul class="record-list clean-list"><li v-for="id in value.campaign.userIds" :key="String(id)" class="record member-record">
          <div class="identity"><ProtectedImage :file="value.users[String(id)]?.profilePictureId" variant="avatar" :fallback="name(id).slice(0, 1)" /><div><h3><RouterLink :to="`/users/${encodeId(id)}`">{{ name(id) }}</RouterLink></h3><small>{{ same(id, value.campaign.masterUserId) ? 'Майстер' : same(id, value.campaign.creatorUserId) ? 'Творець' : 'Учасник' }}</small></div></div>
          <div v-if="manager(value.campaign) && writable(value.campaign) && !same(id, value.campaign.masterUserId)" class="actions">
            <button type="button" @click="command('Передати майстрування', 'PUT', '/master', { description: name(id), body: () => ({ userId: id }) })">Передати майстрування</button>
            <button v-if="!same(id, value.campaign.creatorUserId) && !same(id, viewer?.id)" type="button" @click="command('Вилучити учасника', 'DELETE', `/participants/${encodeId(id)}`, { description: name(id) })">Вилучити</button>
          </div>
        </li></ul>
        <button v-if="member(value.campaign) && writable(value.campaign) && !same(viewer?.id, value.campaign.masterUserId)" type="button" @click="command('Вийти з кампанії', 'DELETE', '/participation')">Вийти з кампанії</button>
      </section>
      <section v-else-if="tab === 'characters'" class="task-section">
        <div class="section-heading"><h2>Персонажі</h2><button v-if="characterWriter(value.campaign)" type="button" class="primary" @click="character()">Додати персонажа</button></div>
        <p v-if="!value.characters?.items.length" class="empty">Персонажів ще немає.</p>
        <ul v-else class="record-list clean-list"><li v-for="item in value.characters.items" :key="String(item.id)" class="record">
          <div class="identity"><ProtectedImage :file="item.pictureId" variant="avatar" :fallback="item.name.slice(0, 1)" /><div><h3>{{ item.name }}</h3><small>{{ name(item.userId) }} · {{ item.isActive ? 'Активний' : 'Неактивний' }}</small></div></div>
          <div v-if="characterWriter(value.campaign) && same(item.userId, viewer?.id)" class="actions"><button type="button" @click="character(item)">Редагувати</button><button type="button" @click="picture(item)">Завантажити портрет</button><button v-if="item.pictureId" type="button" @click="command('Видалити портрет', 'DELETE', `/characters/${encodeId(item.id)}/picture`)">Видалити портрет</button><button type="button" @click="command('Видалити персонажа', 'DELETE', `/characters/${encodeId(item.id)}`)">Видалити персонажа</button></div>
        </li></ul>
        <Pager v-if="value.characters" :page="value.characters.page" :total-pages="value.characters.totalPages" @change="query.toPage" />
      </section>
      <section v-else-if="tab === 'history'" class="task-section"><h2>Історія</h2><p v-if="!value.history?.items.length" class="empty">Подій ще немає.</p><ul v-else class="record-list clean-list"><li v-for="(item, index) in value.history.items" :key="index" class="record"><div><h3>{{ historyNames[item.kind] ?? 'Зміна в кампанії' }}</h3><small>Виконав: {{ name(item.actorUserId) }}</small><ul v-if="historyDetails(item).length" class="clean-list"><li v-for="detail in historyDetails(item)" :key="detail">{{ detail }}</li></ul></div><time :datetime="item.effectiveOn" :title="dateTime(item.recordedAt)">{{ dateOnly(item.effectiveOn) }}</time></li></ul><Pager v-if="value.history" :page="value.history.page" :total-pages="value.history.totalPages" @change="query.toPage" /></section>
      <section v-else-if="tab === 'manage'" class="task-section">
        <template v-if="manager(value.campaign)"><h2>Керування кампанією</h2><div class="task-group"><h3>Стан кампанії</h3><div class="actions"><button v-for="status in ['Ongoing','Paused','Ended'].filter(status => status !== value!.campaign.status && (status !== 'Paused' || value!.campaign.status !== 'Ended'))" :key="status" type="button" @click="command(status === 'Ended' ? 'Завершити кампанію' : status === 'Paused' ? 'Призупинити кампанію' : 'Відновити кампанію', 'PUT', '/status', { body: () => ({ status }), description: status === 'Ended' ? 'Майбутні повторювані сесії буде вилучено.' : undefined })">{{ status === 'Ended' ? 'Завершити' : status === 'Paused' ? 'Призупинити' : 'Відновити' }}</button></div></div>
          <div class="task-group"><h3>{{ value.campaign.isOneshot ? 'Формат гри' : 'Розклад' }}</h3><button v-if="value.campaign.isOneshot" type="button" @click="schedule(value.campaign, true)">Перетворити на кампанію</button><button v-else-if="writable(value.campaign)" type="button" @click="schedule(value.campaign)">Змінити розклад</button></div></template>
        <p v-else class="error-panel" role="alert">Керування доступне активному творцю або майстру.</p>
      </section>
      <section v-else class="task-section"><h2>Про кампанію</h2><dl class="facts"><dt>Ігрова система</dt><dd><RouterLink v-if="value.game" :to="`/games/${encodeId(value.game.id)}`">{{ value.game.name }}</RouterLink><span v-else>Недоступна</span></dd><dt>Майстер</dt><dd>{{ name(value.campaign.masterUserId) }}</dd><dt>Творець</dt><dd>{{ name(value.campaign.creatorUserId) }}</dd><template v-if="value.campaign.schedule"><dt>Дні обліку</dt><dd>{{ value.campaign.schedule.weekdays.map(label).join(', ') }}</dd><dt>Початок обліку</dt><dd>{{ dateOnly(value.campaign.schedule.trackingStartDate) }}</dd></template></dl></section>
    </template>
  </LoadState>
</template>

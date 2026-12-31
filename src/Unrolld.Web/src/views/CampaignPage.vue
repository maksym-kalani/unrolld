<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, ref, watch } from 'vue'
import { ApiError, apiPath, wireId } from '../api/client.ts'
import type { Id } from '../api/client.ts'
import type { Campaign, CampaignEvent, Character, GameDetail, Session, User } from '../api/model.ts'
import { openCommand, options } from '../commands.ts'
import type { Command, Field, Values } from '../commands.ts'
import GameName from '../components/GameName.vue'
import LoadState from '../components/LoadState.vue'
import { mediaTypes, selectedFile } from '../forms.ts'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { client, identity, notice, viewer } from '../session.ts'
import { asId, dateOnly, dateTime, encodeId, label, same, useDirectAction, useLoad, useQuery, weekdays } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const campaignId = () => asId(query.route.params.id)
const tab = computed(() => ['characters', 'history'].includes(String(query.route.params.section)) ? String(query.route.params.section) : 'sessions')
const sessionStatus = computed(() => query.read('status') || 'Planned')
const pastOpen = ref(false)
watch(() => query.route.params.id, () => { pastOpen.value = !!query.read('pastPage') }, { immediate: true })
const member = (record: Campaign) => record.userIds.some(id => same(id, viewer.value?.id))
const manager = (record: Campaign) => member(record) && (same(record.creatorUserId, viewer.value?.id) || same(record.masterUserId, viewer.value?.id))
const writable = (record: Campaign) => record.status === 'Ongoing' || record.status === 'Paused'
const characterWriter = (record: Campaign) => writable(record) && member(record) && !same(record.masterUserId, viewer.value?.id)
const tabs = computed(() => [['sessions', t('overview')], ['characters', t('characters')], ['history', t('history')]])
const path = () => `/api/campaigns/${campaignId()}`
const tabPath = (section: string) => `/campaigns/${campaignId()}/${section}`
const tabLink = (section: string) => ({ path: tabPath(section), query: { from: returnPath.value === '/campaigns' ? undefined : returnPath.value } })
const returnPath = computed(() => { const from = query.read('from'); return /^\/campaigns\?(?!.*[\\#\r\n])/.test(from) ? from : '/campaigns' })
async function activeCharacters(signal: AbortSignal) {
  const active = new Map<string, Character[]>()
  for (let page = 1; ; page++) {
    const result = await client.request<Page<Character>>(apiPath(`${path()}/characters`, { page, pageSize: 100 }), { signal })
    for (const item of result.items) {
      if (!item.isActive) continue
      const key = encodeId(item.userId)
      const list = active.get(key) ?? []
      list.push(item)
      active.set(key, list)
    }
    if (page >= result.totalPages) return active
  }
}
async function campaignGame(gameId: Id, signal: AbortSignal) {
  try { return await client.request<GameDetail>(`/api/games/${encodeId(gameId)}`, { signal }) }
  catch (failure) { if (!(failure instanceof ApiError) || failure.status !== 404) throw failure }
}
async function findSession(wanted: string, signal: AbortSignal) {
  for (const period of ['Upcoming', 'Past']) {
    for (let page = 1; ; page++) {
      const result = await client.request<Page<Session>>(apiPath(`${path()}/sessions`, { period, page, pageSize: 100 }), { signal })
      const session = result.items.find(item => same(item.id, wanted))
      if (session) return { session, past: period === 'Past' }
      if (page >= result.totalPages) break
    }
  }
  throw new ApiError(404)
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
  let previous: Page<Session> | undefined
  let detail: { session: Session; past: boolean } | undefined
  let active: Map<string, Character[]> | undefined
  let characters: Page<Character> | undefined
  let history: Page<CampaignEvent> | undefined
  let game: GameDetail | undefined
  let ids: (Id | null | undefined)[] = []
  if (tab.value === 'sessions') {
    if (query.route.params.item) {
      detail = await findSession(asId(query.route.params.item), signal)
      const { session } = detail
      ids = [session.masterUserId, ...campaign.userIds, ...session.attendedUserIds, ...session.absentUserIds]
    } else {
      function list(period: 'Upcoming' | 'Past', page: number) {
        return client.request<Page<Session>>(apiPath(`${path()}/sessions`, { period, page, status: sessionStatus.value === 'All' ? undefined : sessionStatus.value }), { signal })
      }
      [sessions, previous, active, game] = await Promise.all([
        list('Upcoming', query.page()), list('Past', query.page('pastPage')), activeCharacters(signal), campaignGame(campaign.gameId, signal),
      ])
      ids = [...campaign.userIds, campaign.creatorUserId, campaign.masterUserId,
        ...previous.items.flatMap(item => [...item.attendedUserIds, ...item.absentUserIds]),
        ...sessions.items.flatMap(item => item.absentUserIds)]
    }
  }
  if (tab.value === 'characters') {
    characters = await client.request<Page<Character>>(query.list(`${path()}/characters`), { signal })
    ids = characters.items.map(item => item.userId)
  }
  if (tab.value === 'history') {
    history = await client.request<Page<CampaignEvent>>(query.list(`${path()}/history`), { signal })
    ids = history.items.flatMap(item => [item.actorUserId, ...historyUsers(item).map(([, id]) => id)])
  }
  return { campaign, sessions, previous, session: detail?.session, past: detail?.past, active, characters, history, game, users: await users(ids, signal) }
}, () => query.route.fullPath)
const name = (id?: Id | null) => id == null ? t('notAssigned') : value.value?.users[String(id)]?.userName ?? t('profileUnavailable')
const command = (title: string, method: Command['method'], suffix: string, config: Partial<Command> = {}) => openCommand({ title, submit: title, method, path: path() + suffix, refreshed: () => reload(true), reconcile: () => reload(), ...config })
const { run, busy } = useDirectAction(() => reload(true))
const days = (current?: string[]): Field => ({ name: 'weekdays', label: t('scheduledWeekdays'), type: 'multi', value: current ?? ['Monday'], options: options(weekdays, label) })
function schedule(campaign: Campaign, convert = false) {
  command(convert ? t('convertToACampaign') : t('changeSchedule'), convert ? 'POST' : 'PUT', convert ? '/convert-to-recurring' : '/schedule', {
    description: convert ? t('theDatedSessionWillStayThe') : undefined,
    fields: [days(campaign.schedule?.weekdays), ...(!convert ? [{ name: 'trackingStartDate', label: t('trackingStartDate'), type: 'date' as const, value: campaign.schedule?.trackingStartDate }] : [])],
    body: values => {
      if (!Array.isArray(values.weekdays) || !values.weekdays.length) throw new RangeError(t('selectTheScheduledWeekdays'))
      return { weekdays: values.weekdays, ...(values.trackingStartDate ? { trackingStartDate: values.trackingStartDate } : {}) }
    },
  })
}
const uploadingPortrait = ref(false)
const portraitField = (): Field => ({ name: 'file', label: t('portrait'), type: 'file', accept: mediaTypes })
function character(item?: Character) {
  const source = query.route.path
  const endpoint = path() + '/characters'
  const epoch = identity.value
  let portrait: FormData | undefined
  command(item ? t('editCharacter') : t('addCharacter'), item ? 'PUT' : 'POST', item ? `/characters/${encodeId(item.id)}` : '/characters', {
    fields: [{ name: 'name', label: t('characterName'), value: item?.name, required: true, max: 200 },
      { name: 'isActive', label: t('activeCharacter'), type: 'checkbox', value: item?.isActive ?? true },
      ...(item ? [] : [portraitField()])],
    body: values => {
      portrait = values.file ? selectedFile(values, 10, 'image') : undefined
      return { name: values.name, isActive: values.isActive }
    },
    refreshed: async result => {
      if (portrait) {
        uploadingPortrait.value = true
        const saved = result as Character
        try { await client.request(`${endpoint}/${encodeId(saved.id)}/picture`, { method: 'POST', body: portrait }) }
        catch { if (identity.value === epoch) notice.value = t('portraitFailed', { p1: saved.name }) }
        finally { uploadingPortrait.value = false }
      }
      if (epoch === identity.value && query.route.path === source) await reload(true)
    },
  })
}
function picture(item: Character) {
  command(t('uploadPortrait'), 'POST', `/characters/${encodeId(item.id)}/picture`, {
    fields: [{ ...portraitField(), required: true }],
    body: values => selectedFile(values, 10, 'image'),
  })
}
function campaignPicture(campaign: Campaign) {
  command(campaign.pictureId ? t('replaceImage') : t('uploadImage'), 'POST', '/picture', {
    fields: [{ name: 'file', label: t('campaignImage'), type: 'file', accept: mediaTypes, required: true }],
    body: values => selectedFile(values, 10, 'image'),
  })
}
function invite() {
  command(t('inviteParticipant'), 'POST', '/invitations', {
    fields: [{ name: 'userId', label: t('username'), type: 'user', excluded: value.value?.campaign.userIds, required: true }],
    body: (values: Values) => ({ userId: wireId(String(values.userId)) }),
  })
}
const sessionLink = (item: Session) => ({ path: `${tabPath('sessions')}/${encodeId(item.id)}`, query: {
  ...tabLink('sessions').query, sessionPage: query.read('page') || undefined, sessionStatus: query.read('status') || undefined,
  pastPage: pastOpen.value ? query.page('pastPage') : undefined,
} })
const sessionPath = (item: Session, suffix = '') => `/sessions/${encodeId(item.id)}${suffix}`
function dateDialog(item: Session) {
  command(item.date ? t('rescheduleSession') : t('setDate'), 'PUT', sessionPath(item, '/date'), {
    fields: [{ name: 'date', label: t('sessionDate'), type: 'date', value: item.date, required: true }], body: fields => ({ date: fields.date }),
  })
}
function cancelSession(item: Session) {
  return run(path() + sessionPath(item, '/cancellation'), item.isExplicitlyCancelled ? 'DELETE' : 'PUT')
}
function changeStatus(campaign: Campaign, status: string) {
  if (status !== 'Ended') return run(path() + '/status', 'PUT', { status })
  const description = campaign.isOneshot ? t('endEffect') : `${t('endScheduleEffect')} ${t('endEffect')}`
  command(t('endCampaign'), 'PUT', '/status', { title: t('endQuestion', { p1: campaign.name }), description, cancel: t('keepCampaign'), body: () => ({ status }) })
}
function absence(item: Session, ids: Id[], remove = false) {
  const choices = ids.map(id => ({ value: encodeId(id), label: value.value?.users[String(id)]?.userName ?? t('user2', { p1: encodeId(id) }) }))
  command(remove ? t('removeAbsence') : t('markAbsent'), remove ? 'DELETE' : 'PUT', '', {
    description: dateOnly(item.date),
    fields: [{ name: 'userId', type: 'select', label: t('participant'), required: true, value: choices[0]?.value, options: choices }],
    path: values => path() + sessionPath(item, `/absences/${wireId(String(values.userId))}`),
  })
}
const sessionGroups = computed(() => {
  const record = value.value
  if (!record?.sessions || !record.previous) return []
  return [
    { past: true, page: record.previous },
    { past: false, page: record.sessions },
  ].filter(group => !group.past || group.page.totalCount)
})
function sessionPage(past: boolean, page: number) {
  if (!past) return query.toPage(page)
  return query.router.push({ query: { ...query.route.query, pastPage: page } })
}
function available(campaign: Campaign, item: Session) {
  if (item.status === 'Held') return item.attendedUserIds
  return campaign.userIds.filter(id => !item.absentUserIds.some(absent => same(absent, id)))
}
const sessionMembers = (campaign: Campaign, session: Session) => [...new Set([...campaign.userIds, ...session.attendedUserIds, ...session.absentUserIds].map(encodeId))]
const historyNames = computed<Record<string, string>>(() => ({ CampaignCreated: t('campaignCreated'), CampaignPaused: t('campaignPaused'), CampaignResumed: t('campaignResumed'), CampaignReactivated: t('campaignReactivated'), CampaignModeChanged: t('formatChanged'), CampaignCompleted: t('campaignEnded'), CampaignMasterAssigned: t('gameMasterAssigned'), CampaignMasterChanged: t('gameMasterChanged'), CampaignMasterAssignmentEnded: t('gameMasterAssignmentEnded'), CampaignParticipantLeft: t('participantLeft'), CampaignParticipantRemoved: t('participantRemoved'), CampaignParticipationStarted: t('participantJoined'), CampaignParticipationEnded: t('participationEnded') }))
function historyUsers(item: CampaignEvent): [string, Id][] {
  const names = { participantUserId: t('participant'), masterUserId: t('gameMaster'), previousMasterUserId: t('previousGameMaster'), newMasterUserId: t('newGameMaster') }
  return Object.entries(names).flatMap(([key, label]) => {
    const id = item.context[key]
    return typeof id === 'number' || typeof id === 'bigint' ? [[label, id] as [string, Id]] : []
  })
}
function historyDetails(item: CampaignEvent) {
  const ctx = item.context
  const details = historyUsers(item).map(([title, id]) => `${title}: ${name(id)}`)
  if (typeof ctx.previousStatus === 'string') details.push(t('previousStatus', { p1: label(ctx.previousStatus) }))
  if (typeof ctx.newStatus === 'string') details.push(t('newStatus', { p1: label(ctx.newStatus) }))
  if (typeof ctx.previousIsOneshot === 'boolean') details.push(t('previousFormat', { p1: ctx.previousIsOneshot ? t('oneShot') : t('campaign') }))
  const format = ctx.newIsOneshot ?? ctx.initialIsOneshot
  if (typeof format === 'boolean') details.push(t('format', { p1: format ? t('oneShot') : t('campaign') }))
  return details
}
</script>

<template>
  <LoadState :error="error" :loading="loading && !value" @retry="reload()">
    <template v-if="value">
      <header class="page-heading"><nav class="breadcrumb" :aria-label="t('breadcrumb')"><RouterLink :to="returnPath">{{ t('myCampaigns') }}</RouterLink></nav><h1><GameName :name="value.campaign.name" :logo="value.campaign.gameLogoId" /></h1></header>
      <div class="campaign-context"><span>{{ value.campaign.isOneshot ? t('oneShot2') : t('recurringCampaign') }}</span><span>{{ label(value.campaign.status) }}</span></div>
      <nav class="local-tabs campaign-tabs" :aria-label="t('campaignSections')"><RouterLink v-for="[section, title] in tabs" :key="section" :to="tabLink(section)" :aria-current="tab === section ? 'page' : undefined">{{ title }}</RouterLink></nav>
      <div :class="{ 'campaign-overview': value.sessions }">
      <section v-if="tab === 'sessions'" class="session-panel">
        <template v-if="value.session">
          <RouterLink :to="{ ...tabLink('sessions'), query: { ...tabLink('sessions').query, page: query.read('sessionPage') || undefined, status: query.read('sessionStatus') || undefined, pastPage: query.read('pastPage') || undefined } }">{{ t('allSessions') }}</RouterLink>
          <div class="section-heading"><h2>{{ dateOnly(value.session.date) }}</h2><span>{{ label(value.session.status) }}</span></div>
          <p>{{ t('sessionGameMaster') }} {{ name(value.session.masterUserId) }}</p>
          <div v-if="writable(value.campaign) && member(value.campaign)" class="actions task-actions task-group">
            <button v-if="!value.past && (value.session.date || (manager(value.campaign) && value.campaign.status === 'Ongoing'))" type="button" @click="dateDialog(value.session)">{{ value.session.date ? t('reschedule') : t('setDate') }}</button>
            <template v-if="!value.campaign.isOneshot && value.session.date">
              <button v-if="value.session.isExplicitlyCancelled || value.session.status !== 'Cancelled'" type="button" :disabled="busy" @click="cancelSession(value.session)">{{ value.session.isExplicitlyCancelled ? t('restoreSession') : t('cancelSession') }}</button>
              <button v-if="manager(value.campaign) && value.past" type="button" @click="command(t('deletePastSession'), 'DELETE', sessionPath(value.session), { title: t('sessionQuestion', { p1: dateOnly(value.session.date) }), description: t('sessionEffect'), cancel: t('keepSession'), refreshed: () => { void query.router.push(tabLink('sessions')) } })">{{ t('deleteSession') }}</button>
            </template>
          </div>
          <div class="task-group"><h3>{{ t('attendance') }}</h3><ul class="record-list clean-list"><li v-for="id in sessionMembers(value.campaign, value.session)" :key="id" class="record">
            <div><RouterLink :to="`/users/${id}`">{{ name(wireId(id)) }}</RouterLink><small>{{ value.session.absentUserIds.some(item => same(item, id)) ? t('markedAbsent') : value.session.attendedUserIds.some(item => same(item, id)) ? t('attendanceRecorded') : t('noAttendanceRecorded') }}</small></div>
            <button v-if="writable(value.campaign) && member(value.campaign) && value.session.date" type="button" :disabled="busy" @click="run(path() + sessionPath(value.session, `/absences/${id}`), value.session.absentUserIds.some(item => same(item, id)) ? 'DELETE' : 'PUT')">{{ value.session.absentUserIds.some(item => same(item, id)) ? t('removeAbsence') : t('markAbsent') }}</button>
          </li></ul></div>
        </template>
        <template v-else>
          <div class="section-heading"><h2>{{ t('sessions') }}</h2><label>{{ t('status') }} <select :value="sessionStatus" @change="query.set({ from: query.read('from') || undefined, status: ($event.target as HTMLSelectElement).value })"><option value="All">{{ t('all') }}</option><option v-for="item in ['Planned','Held','Cancelled']" :key="item" :value="item">{{ label(item) }}</option></select></label></div>
          <component v-for="{ past, page } in sessionGroups" :key="String(past)" :is="past ? 'details' : 'div'"
            :class="past ? 'past-sessions' : 'upcoming-sessions'" :open="past && pastOpen"
            @toggle="pastOpen = ($event.target as HTMLDetailsElement).open">
            <summary v-if="past">{{ t('previousSessions') }} ({{ page.totalCount }})</summary>
            <p v-if="!page.items.length" class="empty">{{ sessionStatus !== 'All' ? t('noSessionsMatchTheseFilters') : t('noUpcomingSessions') }}</p>
            <ul v-else class="clean-list">
              <li v-for="session in page.items" :key="String(session.id)" class="session-card">
                <div class="section-heading">
                  <h3><RouterLink :to="sessionLink(session)">{{ dateOnly(session.date) }}</RouterLink></h3>
                  <span class="status">{{ label(session.status) }}</span>
                </div>
                <div v-if="writable(value.campaign) && member(value.campaign)" class="actions task-actions">
                  <button v-if="!past && (session.date || (manager(value.campaign) && value.campaign.status === 'Ongoing'))" type="button" @click="dateDialog(session)">{{ session.date ? t('reschedule') : t('setDate') }}</button>
                  <template v-if="session.date">
                    <button v-if="!value.campaign.isOneshot && (session.isExplicitlyCancelled || session.status !== 'Cancelled')" type="button" :disabled="busy" @click="cancelSession(session)">{{ session.isExplicitlyCancelled ? t('restoreSession') : t('cancelSession') }}</button>
                    <button v-if="available(value.campaign, session).length" type="button" @click="absence(session, available(value.campaign, session))">{{ t('markAbsent') }}</button>
                    <button v-if="session.absentUserIds.length" type="button" @click="absence(session, session.absentUserIds, true)">{{ t('removeAbsence') }}</button>
                  </template>
                </div>
              </li>
            </ul>
            <Pager :page="page.page" :total-pages="page.totalPages" @change="sessionPage(past, $event)" />
          </component>
        </template>
      </section>
      <section v-if="value.sessions" class="member-panel">
        <div class="section-heading"><h2>{{ t('participants') }}</h2><button v-if="manager(value.campaign) && writable(value.campaign)" type="button" class="primary" @click="invite">{{ t('inviteParticipant') }}</button></div>
        <ul class="record-list clean-list"><li v-for="id in value.campaign.userIds" :key="String(id)" class="record member-record">
          <div class="identity"><ProtectedImage :file="value.users[String(id)]?.profilePictureId" variant="avatar" :fallback="name(id).slice(0, 1)" /><div><h3><RouterLink :to="`/users/${encodeId(id)}`">{{ name(id) }}</RouterLink></h3><small>{{ same(id, value.campaign.masterUserId) ? t('gameMaster') : same(id, value.campaign.creatorUserId) ? t('creator') : t('participant') }}</small></div></div>
          <ul v-if="value.active?.has(String(id))" class="active-characters clean-list">
            <li v-for="hero in value.active.get(String(id))" :key="String(hero.id)">
              {{ hero.name }}<ProtectedImage v-if="hero.pictureId" :file="hero.pictureId" variant="avatar" />
            </li>
          </ul>
          <div v-if="manager(value.campaign) && writable(value.campaign) && !same(id, value.campaign.masterUserId)" class="actions task-actions">
            <button type="button" @click="command(t('transferGameMasterRole'), 'PUT', '/master', { title: t('transferQuestion', { p1: name(id) }), description: t('transferEffect'), cancel: t('keepMaster'), body: () => ({ userId: id }) })">{{ t('transferGameMasterRole') }}</button>
            <button v-if="!same(id, value.campaign.creatorUserId) && !same(id, viewer?.id)" type="button" @click="command(t('removeParticipant'), 'DELETE', `/participants/${encodeId(id)}`, { title: t('removeMemberQuestion', { p1: name(id) }), description: t('removeMemberEffect'), cancel: t('keepMember') })">{{ t('remove2') }}</button>
          </div>
        </li></ul>
        <button v-if="member(value.campaign) && writable(value.campaign) && !same(viewer?.id, value.campaign.masterUserId)" type="button" @click="command(t('leaveCampaign'), 'DELETE', '/participation', { title: t('leaveQuestion', { p1: value.campaign.name }), description: t('leaveEffect'), cancel: t('stay'), submit: t('leave') })">{{ t('leaveCampaign') }}</button>
      </section>
      <section v-else-if="tab === 'characters'" class="task-section">
        <div class="section-heading"><h2>{{ t('characters') }}</h2><button v-if="characterWriter(value.campaign)" type="button" class="primary" :disabled="uploadingPortrait" @click="character()">{{ t('addCharacter') }}</button></div>
        <p v-if="!value.characters?.items.length" class="empty">{{ t('noCharactersYet') }}</p>
        <ul v-else class="record-list clean-list"><li v-for="item in value.characters.items" :key="String(item.id)" class="record">
          <div class="identity"><ProtectedImage :file="item.pictureId" variant="avatar" :fallback="item.name.slice(0, 1)" /><div><h3>{{ item.name }}</h3><small>{{ name(item.userId) }} · {{ item.isActive ? t('active') : t('inactive') }}</small></div></div>
          <div v-if="characterWriter(value.campaign) && same(item.userId, viewer?.id)" class="actions task-actions"><button type="button" @click="character(item)">{{ t('edit') }}</button><button type="button" @click="picture(item)">{{ t('uploadPortrait') }}</button><button v-if="item.pictureId" type="button" @click="command(t('deletePortrait'), 'DELETE', `/characters/${encodeId(item.id)}/picture`, { title: t('portraitQuestion', { p1: item.name }), description: t('portraitEffect'), cancel: t('keepImage') })">{{ t('deletePortrait') }}</button><button type="button" @click="command(t('deleteCharacter'), 'DELETE', `/characters/${encodeId(item.id)}`, { title: t('characterQuestion', { p1: item.name }), description: t('characterEffect'), submit: t('deleteForever'), cancel: t('keepCharacter') })">{{ t('deleteCharacter') }}</button></div>
        </li></ul>
        <Pager v-if="value.characters" :page="value.characters.page" :total-pages="value.characters.totalPages" @change="query.toPage" />
      </section>
      <section v-else-if="tab === 'history'" class="task-section"><h2>{{ t('history') }}</h2><p v-if="!value.history?.items.length" class="empty">{{ t('noEventsYet') }}</p><ul v-else class="record-list clean-list"><li v-for="(item, index) in value.history.items" :key="index" class="record"><div><h3>{{ historyNames[item.kind] ?? t('campaignChange') }}</h3><small>{{ t('actionBy') }} {{ name(item.actorUserId) }}</small><ul v-if="historyDetails(item).length" class="clean-list"><li v-for="detail in historyDetails(item)" :key="detail">{{ detail }}</li></ul></div><time :datetime="item.effectiveOn" :title="dateTime(item.recordedAt)">{{ dateOnly(item.effectiveOn) }}</time></li></ul><Pager v-if="value.history" :page="value.history.page" :total-pages="value.history.totalPages" @change="query.toPage" /></section>
      <aside v-if="value.sessions" class="campaign-side">
      <section class="about-panel">
        <h2>{{ t('aboutTheCampaign') }}</h2>
        <ProtectedImage v-if="value.campaign.pictureId" :file="value.campaign.pictureId" variant="campaign-picture" :alt="value.campaign.name" />
        <div v-if="manager(value.campaign) && writable(value.campaign)" class="actions task-actions">
          <button type="button" @click="campaignPicture(value.campaign)">{{ value.campaign.pictureId ? t('replaceImage') : t('uploadImage') }}</button>
          <button v-if="value.campaign.pictureId" type="button" @click="command(t('deleteImage'), 'DELETE', '/picture', { title: t('campaignImageQuestion', { p1: value.campaign.name }), description: t('campaignImageEffect'), cancel: t('keepImage') })">{{ t('deleteImage') }}</button>
        </div>
        <dl class="facts">
          <dt>{{ t('gameSystem') }}</dt>
          <dd><RouterLink v-if="value.game" :to="`/games/${encodeId(value.game.id)}`"><GameName :name="value.game.name" :logo="value.game.logoId" /></RouterLink><span v-else>{{ t('unavailable') }}</span></dd>
          <dt>{{ t('gameMaster') }}</dt><dd>{{ name(value.campaign.masterUserId) }}</dd>
          <dt>{{ t('creator') }}</dt><dd>{{ name(value.campaign.creatorUserId) }}</dd>
          <template v-if="value.campaign.schedule">
            <dt>{{ t('scheduledWeekdays') }}</dt><dd>{{ value.campaign.schedule.weekdays.map(label).join(', ') }}</dd>
            <dt>{{ t('trackingStartDate') }}</dt><dd>{{ dateOnly(value.campaign.schedule.trackingStartDate) }}</dd>
          </template>
        </dl>
      </section>
      <section v-if="manager(value.campaign)" class="management-panel">
        <h2>{{ t('campaignManagement') }}</h2><div class="task-group"><h3>{{ t('campaignStatus') }}</h3><div class="actions task-actions"><button v-for="status in ['Ongoing','Paused','Ended'].filter(status => status !== value!.campaign.status && (status !== 'Paused' || value!.campaign.status !== 'Ended'))" :key="status" type="button" :disabled="busy" @click="changeStatus(value.campaign, status)">{{ status === 'Ended' ? t('end') : status === 'Paused' ? t('pause') : t('restore') }}</button></div></div>
          <div class="task-group"><h3>{{ value.campaign.isOneshot ? t('gameFormat') : t('schedule') }}</h3><button v-if="value.campaign.isOneshot" type="button" @click="schedule(value.campaign, true)">{{ t('convertToACampaign') }}</button><button v-else-if="writable(value.campaign)" type="button" @click="schedule(value.campaign)">{{ t('changeSchedule') }}</button></div>
      </section>
      </aside>
      </div>
    </template>
  </LoadState>
</template>

import { onScopeDispose, ref } from 'vue'
import { t } from './i18n/index.ts'
import { openCommand, options, text } from './commands.ts'
import type { Field, PickerChoice, Values } from './commands.ts'
import type { Campaign, Game, GameLink } from './api/model.ts'
import { client, identity, notice, viewer } from './session.ts'
import { encodeId, fileBody, label, useQuery, weekdays } from './state.ts'
import type { Page } from './state.ts'
import { apiPath, wireId } from './api/client.ts'
import type { Id } from './api/client.ts'

export const mediaTypes = 'image/jpeg,image/png,image/webp'
export function selectedFile(values: Values, max: number, kind: 'image' | 'pdf') {
  const file = values.file
  if (!(file instanceof File) || !file.size || file.size > max * 1048576) throw new RangeError(t('theFileMustBeBetween1', { p1: max }))
  const types = kind === 'pdf' ? ['application/pdf'] : mediaTypes.split(',')
  if (!types.includes(file.type)) throw new RangeError(kind === 'pdf' ? t('selectAPdf') : t('selectAJpegPngOrWebp'))
  return fileBody(file)
}

export function linkFields(links: { name: string; url: string }[], limit = Infinity): Field[] {
  return [{ name: 'links', label: t('links'), type: 'links', value: links.map(link => ({ ...link })), max: limit }]
}

export function readLinks(values: Values): GameLink[] {
  const items = (Array.isArray(values.links) ? values.links : []).filter((item): item is GameLink => typeof item === 'object' && 'url' in item && !!(item.name || item.url))
  if (items.some(item => !item.name || !item.url)) throw new RangeError(t('eachLinkNeedsANameAnd'))
  return items
}

export type GameImage = { slot: 'logo' | 'artwork'; label: string; body: FormData }

export function editGame(game: Game | undefined, refreshed: (result: Game, images: GameImage[]) => unknown, reconcile: () => boolean | Promise<boolean>) {
  const title = game ? t('editGame') : t('addGame')
  const media = [{ name: 'logo', label: t('gameLogo') }, { name: 'artwork', label: t('gameCover') }] as const
  let images: GameImage[] = []
  openCommand({ title, submit: game ? t('saveGame') : t('addGame'), method: game ? 'PUT' : 'POST', path: game ? `/api/games/${wireId(game.id)}` : '/api/games',
    fields: [{ name: 'name', label: t('gameName'), required: true, max: 200, value: game?.name }, { name: 'description', label: t('description'), type: 'textarea', max: 5000, value: game?.description },
      ...(!game ? [{ name: 'tags', label: t('commaSeparatedTags') },
        ...media.map(field => ({ ...field, type: 'file' as const, accept: mediaTypes }))] : []), ...linkFields(game?.links ?? [])],
    body: values => {
      const fields = { name: values.name, description: values.description || null, links: readLinks(values) }
      if (game) return fields
      images = media.filter(field => values[field.name]).map(({ name, label }) => ({
        slot: name, label, body: selectedFile({ file: values[name] }, 10, 'image'),
      }))
      return { ...fields, tags: text(values, 'tags').split(',').map(value => value.trim()).filter(Boolean) }
    },
    refreshed: result => refreshed(result as Game, images), reconcile,
  })
}

export function createCampaign(game: Game | undefined, complete: (campaign: Campaign, picture: FormData | undefined, invitees: PickerChoice[], openDetails: boolean) => Promise<void>, reconcile: (name: string, gameId: string) => Promise<boolean>, actor?: Id) {
  let picture: FormData | undefined
  let invitees: PickerChoice[] = []
  const gameId = (values: Values) => game ? encodeId(game.id) : text(values, 'gameId')
  const saved = (result: unknown, openDetails: boolean) => {
    if (result && typeof result === 'object' && 'id' in result) return complete(result as Campaign, picture, invitees, openDetails)
  }
  openCommand({ title: t('newCampaign'), description: game?.name, logoId: game?.logoId, submit: t('createCampaign'), method: 'POST', path: '/api/campaigns',
    fields: [
      { name: 'name', label: t('name'), required: true, max: 200 },
      ...(!game ? [{ name: 'gameId', label: t('game'), type: 'game' as const, required: true }] : []),
      { name: 'isOneshot', label: t('oneShot2'), type: 'checkbox' },
      { name: 'oneshotSessionDate', label: t('oneShotDate'), type: 'date', visible: values => !!values.isOneshot },
      { name: 'weekdays', label: t('scheduledWeekdays'), type: 'multi', value: ['Monday'], options: options(weekdays, label), visible: values => !values.isOneshot },
      { name: 'trackingStartDate', label: t('trackingStartDate'), type: 'date', visible: values => !values.isOneshot },
      { name: 'invitees', label: t('inviteParticipantsOptional'), type: 'users', excluded: actor === undefined ? [] : [actor] },
      { name: 'file', label: t('campaignImage'), type: 'file', accept: mediaTypes },
    ],
    body: values => {
      if (!values.isOneshot && (!Array.isArray(values.weekdays) || !values.weekdays.length)) throw new RangeError(t('selectTheScheduledWeekdays'))
      const selectedGame = wireId(gameId(values))
      picture = values.file ? selectedFile(values, 10, 'image') : undefined
      const excluded = new Set(actor === undefined ? [] : [encodeId(actor)])
      invitees = []
      if (Array.isArray(values.invitees)) for (const item of values.invitees) {
        if (typeof item !== 'object' || !('id' in item)) continue
        const id = encodeId(item.id)
        if (excluded.has(id)) continue
        excluded.add(id)
        invitees.push({ id, label: item.label })
      }
      const format = values.isOneshot ? { oneshotSessionDate: values.oneshotSessionDate || null }
        : { schedule: { weekdays: values.weekdays, trackingStartDate: values.trackingStartDate || null } }
      return { name: values.name, gameId: selectedGame, isOneshot: values.isOneshot, ...format }
    },
    refreshed: result => saved(result, true),
    refreshedAfterClose: result => saved(result, false),
    reconcileFor: values => { const name = text(values, 'name'); const id = gameId(values); return () => reconcile(name, id) },
  })
}

let refreshCampaignList: (() => Promise<boolean>) | undefined

export function useCampaignCreation(reloadList?: () => Promise<boolean>) {
  const { route, router } = useQuery()
  const creating = ref(false)
  if (reloadList) {
    refreshCampaignList = reloadList
    onScopeDispose(() => { if (refreshCampaignList === reloadList) refreshCampaignList = undefined })
  }
  function startCampaign(game?: Game) {
    const actor = viewer.value?.id
    if (creating.value || actor === undefined) return
    const epoch = identity.value
    const source = route.fullPath
    const sameActor = () => identity.value === epoch
    createCampaign(game, async (record, picture, invitees, openDetails) => {
      if (!sameActor()) return
      creating.value = true
      try {
        const campaign = `/campaigns/${encodeId(record.id)}`
        const issues: string[] = []
        const unconfirmed: string[] = []
        if (picture) {
          try { await client.request(`/api${campaign}/picture`, { method: 'POST', body: picture }) }
          catch { issues.push(t('imageUploadFailed')) }
        }
        for (const user of invitees) {
          if (!sameActor()) return
          try { await client.request(`/api${campaign}/invitations`, { method: 'POST', body: { userId: wireId(user.id) } }) }
          catch { unconfirmed.push(user.label) }
        }
        if (!sameActor()) return
        if (unconfirmed.length) issues.push(t('campaignInvitesUnconfirmed', { p1: unconfirmed.join(', ') }))
        if (issues.length) notice.value = issues.join(' ')
        if (openDetails && route.fullPath === source) await router.push(`${campaign}/sessions`)
        else if (route.path === '/campaigns') await refreshCampaignList?.()
      } finally { creating.value = false }
    }, async (name, gameId) => {
      const current = route.fullPath
      const target = { path: '/campaigns', query: { gameId } }
      if (router.resolve(target).fullPath === current) {
        if (!await refreshCampaignList?.() || route.fullPath !== current) return false
      } else {
        try { await client.request<Page<Campaign>>(apiPath('/api/campaigns', { gameId, memberUserId: actor, sortBy: 'CreatedAt', sortDirection: 'Desc' })) }
        catch { return false }
        if (!sameActor() || route.fullPath !== current || await router.push(target)) return false
      }
      if (!sameActor()) return false
      notice.value = t('checkWhetherIsInTheList', { p1: name })
      return true
    }, wireId(actor))
  }
  return { creating, startCampaign }
}

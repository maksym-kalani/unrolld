import { t } from './i18n/index.ts'
import { openCommand, options, text } from './commands.ts'
import type { Field, Values } from './commands.ts'
import type { Campaign, Game, GameLink } from './api/model.ts'
import { fileBody, label, weekdays } from './state.ts'
import { wireId } from './api/client.ts'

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
  const items = (Array.isArray(values.links) ? values.links : []).filter((item): item is GameLink => typeof item === 'object' && !!(item.name || item.url))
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

export function createCampaign(game: Game, open: (campaign: Campaign, picture?: FormData) => Promise<void>, reconcile: (name: string) => Promise<boolean>) {
  let picture: FormData | undefined
  openCommand({ title: t('newCampaign'), description: game.name, logoId: game.logoId, submit: t('createCampaign'), method: 'POST', path: '/api/campaigns',
    fields: [
      { name: 'name', label: t('name'), required: true, max: 200 },
      { name: 'isOneshot', label: t('oneShot2'), type: 'checkbox' },
      { name: 'oneshotSessionDate', label: t('oneShotDate'), type: 'date', visible: values => !!values.isOneshot },
      { name: 'weekdays', label: t('scheduledWeekdays'), type: 'multi', value: ['Monday'], options: options(weekdays, label), visible: values => !values.isOneshot },
      { name: 'trackingStartDate', label: t('trackingStartDate'), type: 'date', visible: values => !values.isOneshot },
      { name: 'file', label: t('campaignImage'), type: 'file', accept: mediaTypes },
    ],
    body: values => {
      if (!values.isOneshot && (!Array.isArray(values.weekdays) || !values.weekdays.length)) throw new RangeError(t('selectTheScheduledWeekdays'))
      picture = values.file ? selectedFile(values, 10, 'image') : undefined
      const format = values.isOneshot ? { oneshotSessionDate: values.oneshotSessionDate || null }
        : { schedule: { weekdays: values.weekdays, trackingStartDate: values.trackingStartDate || null } }
      return { name: values.name, gameId: wireId(game.id), isOneshot: values.isOneshot, ...format }
    },
    refreshed: result => { if (result && typeof result === 'object' && 'id' in result) return open(result as Campaign, picture) },
    reconcileFor: values => { const name = text(values, 'name'); return () => reconcile(name) },
  })
}
